using System.Diagnostics;
using System.Management;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using SY.Optimizer.Core.Models;
using SY.Optimizer.Core.Snapshot;
using SY.Optimizer.Windows.Infrastructure;

namespace SY.Optimizer.Windows.Collectors;

internal static class BackupCollector
{
    public static void Collect(SystemSnapshot s)
    {
        var b = new BackupData();
        s.Backup = b;
        FileHistory(b);
        WindowsBackup(b);
        SystemRestore(s, b);
        OneDrive(b);
        Drives(b);
    }

    static void FileHistory(BackupData b)
    {
        try
        {
            var cfgDir = Path.Combine(Env.LocalAppData, @"Microsoft\Windows\FileHistory\Configuration");
            var cfg = new[] { "Config1.xml", "Config2.xml" }.Select(f => Path.Combine(cfgDir, f)).FirstOrDefault(File.Exists);
            if (cfg is null) { b.FileHistoryConfigured = false; return; }
            var xml = File.ReadAllText(cfg);
            var target = Regex.Match(xml, @"<TargetUrl>(.*?)</TargetUrl>", RegexOptions.Singleline).Groups[1].Value.Trim();
            var name = Regex.Match(xml, @"<TargetName>(.*?)</TargetName>", RegexOptions.Singleline).Groups[1].Value.Trim();
            b.FileHistoryConfigured = target.Length > 0;
            b.FileHistoryTarget = target.Length > 0 ? (name.Length > 0 ? $"{name} ({target})" : target) : null;
            if (Env.Reg(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\FileHistory", "ProtectedUpToTime") is long ft && ft > 0)
                b.FileHistoryLastBackup = DateTime.FromFileTimeUtc(ft).ToLocalTime();
        }
        catch { }
    }

    static void WindowsBackup(BackupData b)
    {
        // "Backup and Restore (Windows 7)" stores ValidConfig when a schedule exists; images live in <drive>\WindowsImageBackup\<computer>.
        b.WindowsBackupConfigured = Env.RegKeyExists(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsBackup\ValidConfig");
        foreach (var d in DriveInfo.GetDrives())
        {
            try
            {
                if (!d.IsReady) continue;
                var img = Path.Combine(d.RootDirectory.FullName, "WindowsImageBackup", Environment.MachineName);
                if (!Directory.Exists(img)) continue;
                var when = Directory.GetLastWriteTime(img);
                foreach (var sub in Directory.EnumerateDirectories(img, "Backup *")) { var t = Directory.GetLastWriteTime(sub); if (t > when) when = t; }
                if (b.WindowsBackupLastRun is null || when > b.WindowsBackupLastRun) { b.WindowsBackupLastRun = when; b.WindowsBackupTarget = d.Name; }
            }
            catch { }
        }
        if (b.WindowsBackupLastRun is not null) b.WindowsBackupConfigured = true;
    }

    static void SystemRestore(SystemSnapshot s, BackupData b)
    {
        if (Env.Reg(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows NT\SystemRestore", "DisableSR") is int pol && pol == 1) b.SystemRestoreEnabled = false;
        else if (Env.Reg(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore", "RPSessionInterval") is int iv) b.SystemRestoreEnabled = iv != 0;
        if (!s.IsElevated) { s.Gap(ModuleKind.Backup, "Restore points", "רשימת נקודות השחזור דורשת הרשאות מנהל", "The restore point list requires administrator rights"); return; }
        try
        {
            foreach (var rp in Wmi.Query(@"root\default", "SELECT SequenceNumber, Description, CreationTime, RestorePointType FROM SystemRestore"))
            {
                var created = rp.S("CreationTime") is { } c ? ManagementDateTimeConverter.ToDateTime(c) : DateTime.MinValue;
                b.RestorePoints.Add(new RestorePointInfo(rp.I("SequenceNumber") ?? 0, rp.S("Description") ?? "", created,
                    rp.I("RestorePointType") switch { 0 => "ApplicationInstall", 1 => "ApplicationUninstall", 10 => "DeviceDriverInstall", 12 => "ModifySettings", 13 => "CancelledOperation", _ => "Other" }));
            }
            b.RestorePoints = b.RestorePoints.OrderByDescending(r => r.Created).ToList();
            if (b.RestorePoints.Count > 0) b.SystemRestoreEnabled ??= true;
        }
        catch (Exception ex) { s.Gap(ModuleKind.Backup, "Restore points", $"רשימת נקודות השחזור לא זמינה ({ex.GetType().Name})", $"Restore point list unavailable ({ex.GetType().Name})"); }
    }

    static void OneDrive(BackupData b)
    {
        b.OneDriveRunning = Process.GetProcessesByName("OneDrive").Length > 0;
        try
        {
            using var accounts = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\OneDrive\Accounts");
            if (accounts is null) return;
            var shell = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            using (var usf = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders"))
                if (usf is not null)
                    foreach (var (val, label) in new[] { ("Desktop", "Desktop"), ("Personal", "Documents"), ("My Pictures", "Pictures") })
                        if (usf.GetValue(val, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is string p) shell[label] = Environment.ExpandEnvironmentVariables(p);
            foreach (var name in accounts.GetSubKeyNames())
            {
                using var a = accounts.OpenSubKey(name);
                var folder = a?.GetValue("UserFolder") as string;
                if (string.IsNullOrEmpty(folder)) continue;
                var redirected = shell.Where(kv => kv.Value.StartsWith(folder, StringComparison.OrdinalIgnoreCase)).Select(kv => kv.Key).ToList();
                b.OneDrive.Add(new OneDriveAccount(name.StartsWith("Business", StringComparison.OrdinalIgnoreCase) ? "Business" : "Personal", folder, redirected.Count > 0, redirected));
            }
        }
        catch { }
    }

    static void Drives(BackupData b)
    {
        foreach (var d in DriveInfo.GetDrives())
        {
            try
            {
                if (!d.IsReady || d.DriveType is not (DriveType.Removable or DriveType.Fixed or DriveType.Network)) continue;
                if (d.Name.Equals(Env.SystemDrive, StringComparison.OrdinalIgnoreCase)) continue;
                var fh = Directory.Exists(Path.Combine(d.RootDirectory.FullName, "FileHistory"));
                var img = Directory.Exists(Path.Combine(d.RootDirectory.FullName, "WindowsImageBackup"));
                if (fh || img || d.DriveType == DriveType.Removable && d.TotalSize > 32L * 1024 * 1024 * 1024)
                    b.BackupDrives.Add(new BackupDrive(d.Name.TrimEnd('\\'), d.VolumeLabel, (ulong)d.TotalSize, (ulong)d.AvailableFreeSpace, fh, img));
            }
            catch { }
        }
    }
}
