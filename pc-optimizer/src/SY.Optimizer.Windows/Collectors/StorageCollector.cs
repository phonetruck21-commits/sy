using System.Runtime.InteropServices;
using SY.Optimizer.Core.Models;
using SY.Optimizer.Core.Snapshot;
using SY.Optimizer.Core.Storage;
using SY.Optimizer.Windows.Infrastructure;
using SY.Optimizer.Windows.Native;

namespace SY.Optimizer.Windows.Collectors;

internal static class StorageCollector
{
    public static async Task CollectAsync(SystemSnapshot s, ScanContext ctx)
    {
        var st = new StorageData();
        s.Storage = st;
        var sysRoot = Env.SystemDrive;
        foreach (var d in DriveInfo.GetDrives())
        {
            try
            {
                if (!d.IsReady || d.DriveType is DriveType.CDRom or DriveType.NoRootDirectory or DriveType.Unknown) continue;
                st.Volumes.Add(new VolumeInfo { Name = d.Name.TrimEnd('\\'), Label = d.VolumeLabel, FileSystem = d.DriveFormat, DriveType = d.DriveType.ToString(), TotalBytes = (ulong)d.TotalSize, FreeBytes = (ulong)d.AvailableFreeSpace, IsSystem = d.Name.Equals(sysRoot, StringComparison.OrdinalIgnoreCase) });
            }
            catch { }
        }

        CollectPhysicalDisks(s, st);
        await CollectReliabilityAsync(s, st, ctx);

        ctx.Progress?.Report(new ScanProgress(40, new("מחשב קבצים שניתן לנקות…", "Measuring cleanable files…")));
        foreach (var def in CleanupDefinitions.All)
        {
            ctx.Token.ThrowIfCancellationRequested();
            if (def.Kind == CleanupKind.WindowsUpdateCache && ctx.Mode == ScanMode.Quick) continue;
            var roots = def.Roots().Where(Directory.Exists).ToList();
            if (roots.Count == 0) continue;
            var (size, count, sample) = FileScanner.Measure(roots, def.Filter, 200, def.Recurse, ctx.Token);
            if (count == 0) continue;
            st.Cleanup.Add(new CleanupCategory
            {
                Kind = def.Kind, Title = def.Title, Description = def.Description, SizeBytes = size, FileCount = count, Roots = roots, Files = sample,
                IsPersonal = def.IsPersonal, RequiresAdmin = def.RequiresAdmin, SafeByDefault = def.SafeByDefault, Reversibility = def.Reversibility,
            });
        }

        var rb = new NativeMethods.SHQUERYRBINFO { cbSize = Marshal.SizeOf<NativeMethods.SHQUERYRBINFO>() };
        if (NativeMethods.SHQueryRecycleBin(null, ref rb) == 0) st.RecycleBin = new RecycleBinInfo((ulong)Math.Max(0, rb.i64Size), rb.i64NumItems);

        if (ctx.Deep)
        {
            var root = ctx.LargeScanRoot is { } r && Directory.Exists(r) ? r : ctx.Mode == ScanMode.Pro ? sysRoot : Env.UserProfile;
            st.LargeScanRoot = root;
            ctx.Progress?.Report(new ScanProgress(50, new($"מאתר קבצים ותיקיות גדולים ב-{root}…", $"Finding the largest files and folders in {root}…")));
            var large = await Task.Run(() => FileScanner.ScanLargest(root, 20, null, null, ctx.Token), ctx.Token);
            st.LargestFiles = large.Files; st.LargestFolders = large.Folders;
            if (large.AccessDenied > 0) s.Gap(ModuleKind.Storage, "Large files", $"{large.AccessDenied} תיקיות לא נסרקו עקב הרשאות", $"{large.AccessDenied} folders were skipped due to permissions");

            if (ctx.IncludeDuplicates)
            {
                ctx.Progress?.Report(new ScanProgress(58, new("מחפש קבצים כפולים (Hash)…", "Looking for duplicate files (hash)…")));
                var roots = new[] { Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.MyPictures, Environment.SpecialFolder.MyVideos, Environment.SpecialFolder.MyMusic, Environment.SpecialFolder.Desktop }
                    .Select(Environment.GetFolderPath).Append(CleanupDefinitions.DownloadsFolder()).Where(p => !string.IsNullOrEmpty(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                st.Duplicates = await Task.Run(() => FileScanner.FindDuplicates(roots, 1024 * 1024, 300, null, ctx.Token), ctx.Token);
            }
            FindLeftovers(s, st);
        }
    }

    static void CollectPhysicalDisks(SystemSnapshot s, StorageData st)
    {
        try
        {
            foreach (var o in Wmi.Query(@"root\Microsoft\Windows\Storage", "SELECT DeviceId, FriendlyName, SerialNumber, MediaType, BusType, Size, HealthStatus, OperationalStatus, FirmwareVersion FROM MSFT_PhysicalDisk"))
            {
                st.PhysicalDisks.Add(new PhysicalDiskInfo
                {
                    DeviceId = o.S("DeviceId") ?? "", Model = o.S("FriendlyName") ?? "", Serial = o.S("SerialNumber"), FirmwareVersion = o.S("FirmwareVersion"),
                    MediaType = o.I("MediaType") switch { 3 => "HDD", 4 => "SSD", 5 => "SCM", _ => "Unknown" },
                    BusType = o.I("BusType") switch { 1 => "SCSI", 3 => "ATA", 6 => "FibreChannel", 7 => "USB", 8 => "RAID", 9 => "iSCSI", 10 => "SAS", 11 => "SATA", 12 => "SD", 13 => "MMC", 15 => "FileBackedVirtual", 16 => "StorageSpaces", 17 => "NVMe", _ => "Unknown" },
                    SizeBytes = o.U("Size") ?? 0,
                    HealthStatus = o.I("HealthStatus") switch { 0 => "Healthy", 1 => "Warning", 2 => "Unhealthy", _ => null },
                    OperationalStatus = o.P("OperationalStatus") is ushort[] os ? string.Join(",", os) : null,
                });
            }
        }
        catch (Exception ex) { s.Gap(ModuleKind.Hardware, "Physical disks", $"פרטי כוננים פיזיים לא זמינים ({ex.GetType().Name})", $"Physical disk details unavailable ({ex.GetType().Name})"); }

        try
        {
            var drives = Wmi.Query("SELECT PNPDeviceID, Index FROM Win32_DiskDrive");
            foreach (var p in Wmi.Query(@"root\wmi", "SELECT InstanceName, PredictFailure FROM MSStorageDriver_FailurePredictStatus"))
            {
                var inst = (p.S("InstanceName") ?? "").ToUpperInvariant();
                var match = drives.FirstOrDefault(d => d.S("PNPDeviceID") is { } pnp && inst.StartsWith(pnp.ToUpperInvariant()[..Math.Min(pnp.Length, Math.Max(0, pnp.LastIndexOf('\\')))], StringComparison.Ordinal));
                var idx = match?.I("Index")?.ToString();
                var disk = idx is not null ? st.PhysicalDisks.FirstOrDefault(d => d.DeviceId == idx) : st.PhysicalDisks.Count == 1 ? st.PhysicalDisks[0] : null;
                if (disk is not null) disk.PredictFailure = p.B("PredictFailure");
            }
        }
        catch (Exception) { if (!s.IsElevated) s.Gap(ModuleKind.Hardware, "SMART", "נתוני SMART דורשים הרשאות מנהל", "SMART data requires administrator rights"); }
    }

    static async Task CollectReliabilityAsync(SystemSnapshot s, StorageData st, ScanContext ctx)
    {
        if (st.PhysicalDisks.Count == 0) return;
        const string script = """
            Get-PhysicalDisk | ForEach-Object { $r = $_ | Get-StorageReliabilityCounter -ErrorAction SilentlyContinue
              if ($r) { [pscustomobject]@{ DeviceId=[string]$_.DeviceId; Temperature=$r.Temperature; Wear=$r.Wear; PowerOnHours=$r.PowerOnHours; ReadErrorsUncorrected=$r.ReadErrorsUncorrected; WriteErrorsUncorrected=$r.WriteErrorsUncorrected } } } | ConvertTo-Json -Compress
            """;
        var json = await PowerShell.JsonAsync(script, TimeSpan.FromSeconds(45), ctx.Token);
        var any = false;
        foreach (var r in PowerShell.Items(json))
        {
            var disk = st.PhysicalDisks.FirstOrDefault(d => d.DeviceId == r.Str("DeviceId"));
            if (disk is null) continue;
            any = true;
            disk.TemperatureC = r.Long("Temperature") is > 0 and < 150 and var t ? (int)t : null;
            disk.WearPercent = r.Long("Wear") is >= 0 and <= 100 and var w ? (int)w : null;
            disk.PowerOnHours = r.Long("PowerOnHours") is > 0 and var h ? (ulong)h : null;
            disk.ReadErrorsUncorrected = r.Long("ReadErrorsUncorrected") is >= 0 and var re ? (ulong)re : null;
            disk.WriteErrorsUncorrected = r.Long("WriteErrorsUncorrected") is >= 0 and var we ? (ulong)we : null;
        }
        if (!any) s.Gap(ModuleKind.Hardware, "Disk reliability", s.IsElevated ? "מוני אמינות (טמפרטורה/שחיקה) אינם נתמכים ע\"י הכונן או הבקר" : "מוני אמינות הכונן (טמפרטורה/שחיקה) דורשים הרשאות מנהל",
            s.IsElevated ? "Reliability counters (temperature/wear) are not supported by the drive or controller" : "Drive reliability counters (temperature/wear) require administrator rights");
    }

    static readonly HashSet<string> SystemFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Microsoft", "Windows", "Common Files", "Packages", "WindowsApps", "Windows Defender", "Windows Mail", "Windows Media Player", "Windows NT", "Windows Photo Viewer",
        "Windows Portable Devices", "Windows Security", "WindowsPowerShell", "Internet Explorer", "Microsoft.NET", "dotnet", "ModifiableWindowsApps", "Reference Assemblies",
        "MSBuild", "Uninstall Information", "Temp", "Programs", "Comms", "ConnectedDevicesPlatform", "D3DSCache", "CrashDumps", "PackageManagement", "Publishers",
        "Package Cache", "regid.1991-06.com.microsoft", "SoftwareDistribution", "ssh", "USOPrivate", "USOShared", "Adobe", "Google", "Mozilla", "NVIDIA", "NVIDIA Corporation",
        "Intel", "AMD", "Realtek", "Apple", "Oracle", "Java", "Steam", "Unity", "JetBrains", "SYOptimizer", "IsolatedStorage", "History", "Application Data", "VirtualStore",
    };

    static void FindLeftovers(SystemSnapshot s, StorageData st)
    {
        if (s.Programs is not { Count: > 0 } programs) return;
        var tokens = programs.SelectMany(p => new[] { p.Name, p.Publisher ?? "", p.InstallLocation ?? "" })
            .SelectMany(x => x.Split(new[] { ' ', '\\', '.', '-', '_', '(', ')', ',' }, StringSplitOptions.RemoveEmptyEntries))
            .Where(t => t.Length >= 4).Select(t => t.ToLowerInvariant()).ToHashSet();
        var roots = new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), Env.RoamingAppData, Env.LocalAppData, Env.ProgramData };
        foreach (var root in roots.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            IEnumerable<string> dirs;
            try { dirs = Directory.EnumerateDirectories(root).ToList(); } catch { continue; }
            foreach (var d in dirs)
            {
                var name = Path.GetFileName(d);
                if (SystemFolders.Contains(name) || name.StartsWith('.') || name.StartsWith("{", StringComparison.Ordinal)) continue;
                var parts = name.Split(new[] { ' ', '.', '-', '_' }, StringSplitOptions.RemoveEmptyEntries).Where(t => t.Length >= 4).Select(t => t.ToLowerInvariant()).ToList();
                if (parts.Count == 0 || parts.Any(tokens.Contains)) continue;
                var (size, _, _) = FileScanner.Measure(new[] { d }, null, 1);
                if (size >= 50UL * 1024 * 1024) st.LeftoverFolders.Add($"{d} ({Core.Diagnostics.Fmt.Bytes(size)})");
            }
        }
    }
}
