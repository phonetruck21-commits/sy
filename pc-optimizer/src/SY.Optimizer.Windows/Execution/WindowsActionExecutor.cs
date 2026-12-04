using System.Diagnostics;
using System.ServiceProcess;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;
using SY.Optimizer.Core.Actions;
using SY.Optimizer.Core.Execution;
using SY.Optimizer.Core.Models;
using SY.Optimizer.Core.Snapshot;
using SY.Optimizer.Windows.Collectors;
using SY.Optimizer.Windows.Infrastructure;
using SY.Optimizer.Windows.Native;

namespace SY.Optimizer.Windows.Execution;

/// <summary>
/// Executes allow-listed actions on Windows. Every request is re-validated against <see cref="ActionCatalog"/>; targets are re-read
/// from the system (never trusted from the UI); the original state is captured before any change so it can be undone.
/// Actions that need administrator rights are forwarded to the elevated worker when this process is not elevated.
/// </summary>
public sealed class WindowsActionExecutor : IActionExecutor
{
    readonly ScanMode _mode;
    readonly Func<CancellationToken, Task<ElevatedClient>>? _elevate;
    readonly bool _isElevated = Env.IsElevated;

    /// <param name="elevate">Factory that starts/returns the elevated worker. Null inside the worker itself.</param>
    public WindowsActionExecutor(ScanMode mode, Func<CancellationToken, Task<ElevatedClient>>? elevate)
    {
        _mode = mode;
        _elevate = elevate;
    }

    public static bool NeedsAdmin(ActionRequest r)
    {
        var def = ActionCatalog.Get(r.ActionId);
        if (def is null) return false;
        if (def.RequiresAdmin) return true;
        var p = r.Parameters;
        return r.ActionId switch
        {
            "startup.disable" or "startup.enable" => p.GetValueOrDefault("source") is nameof(StartupSource.RegistryRunMachine) or nameof(StartupSource.RegistryRunMachine32) or nameof(StartupSource.StartupFolderCommon) or nameof(StartupSource.ScheduledTask),
            "cleanup.category" => Enum.TryParse<CleanupKind>(p.GetValueOrDefault("kind"), out var k) && CleanupDefinitions.Get(k).RequiresAdmin,
            _ => false,
        };
    }

    public async Task<ActionResult> ExecuteAsync(ActionRequest request, CancellationToken ct)
    {
        var v = ActionCatalog.Validate(request.ActionId, request.Parameters, _mode);
        if (!v.Ok) return ActionResult.Fail(v.Error!);
        if (NeedsAdmin(request) && !_isElevated)
        {
            if (_elevate is null) return ActionResult.Fail("Administrator rights are required for this action.");
            var client = await _elevate(ct);
            return await client.ExecuteAsync(request, _mode, ct);
        }
        var sw = Stopwatch.StartNew();
        try
        {
            Log.Info($"Execute {request.ActionId} {JsonSerializer.Serialize(request.Parameters)}");
            var r = await Dispatch(request.ActionId, request.Parameters, ct);
            Log.Info($"Result {request.ActionId}: {r.Status} {r.Error}");
            return r with { Duration = sw.Elapsed };
        }
        catch (OperationCanceledException) { return new ActionResult { Status = ActionStatus.Cancelled, Error = "Cancelled", Duration = sw.Elapsed }; }
        catch (UnauthorizedAccessException ex) { return ActionResult.Fail($"Access denied: {ex.Message}") with { Duration = sw.Elapsed }; }
        catch (Exception ex) { Log.Error($"Action {request.ActionId} failed", ex); return ActionResult.Fail($"{ex.GetType().Name}: {ex.Message}") with { Duration = sw.Elapsed }; }
    }

    public async Task<ActionResult> UndoAsync(string actionId, string undoState, CancellationToken ct)
    {
        if (ActionCatalog.Get(actionId) is not { } def) return ActionResult.Fail("Unknown action.");
        if (def.Reversibility is not (Reversibility.Reversible or Reversibility.PartiallyReversible)) return ActionResult.Fail("This action cannot be undone.");
        var needsAdmin = def.RequiresAdmin || UndoNeedsAdmin(actionId, undoState);
        if (needsAdmin && !_isElevated)
        {
            if (_elevate is null) return ActionResult.Fail("Administrator rights are required to undo this action.");
            return await (await _elevate(ct)).UndoAsync(actionId, undoState, ct);
        }
        try
        {
            Log.Info($"Undo {actionId}");
            return actionId switch
            {
                "startup.disable" or "startup.enable" => UndoStartup(undoState),
                "service.setStartType" => await SetServiceStartType(JsonSerializer.Deserialize<ServiceUndo>(undoState)!.Name, JsonSerializer.Deserialize<ServiceUndo>(undoState)!.StartType, ct, captureUndo: false),
                "files.recycle" => await RestoreFromRecycleBin(JsonSerializer.Deserialize<List<string>>(undoState)!, ct),
                "software.uninstallStoreApp" => OpenStorePage(undoState),
                "repair.windowsUpdateReset" => await UndoWindowsUpdateReset(JsonSerializer.Deserialize<WuUndo>(undoState)!, ct),
                "schedule.create" => await TaskSchedulerService.DeleteAsync(undoState, ct),
                "schedule.delete" => await TaskSchedulerService.RestoreXmlAsync(JsonSerializer.Deserialize<TaskUndo>(undoState)!, ct),
                _ => ActionResult.Fail("Undo is not implemented for this action."),
            };
        }
        catch (Exception ex) { Log.Error($"Undo {actionId} failed", ex); return ActionResult.Fail($"{ex.GetType().Name}: {ex.Message}"); }
    }

    static bool UndoNeedsAdmin(string actionId, string undoState) => actionId is "startup.disable" or "startup.enable"
        && JsonSerializer.Deserialize<StartupUndo>(undoState) is { } u && (u.Hive == "HKLM" || u.Source == nameof(StartupSource.ScheduledTask));

    Task<ActionResult> Dispatch(string id, IReadOnlyDictionary<string, string> p, CancellationToken ct) => id switch
    {
        "startup.disable" => Task.FromResult(SetStartup(p, enable: false)),
        "startup.enable" => Task.FromResult(SetStartup(p, enable: true)),
        "service.setStartType" => SetServiceStartType(p["name"], p["startType"], ct),
        "cleanup.category" => CleanCategory(Enum.Parse<CleanupKind>(p["kind"]), ct),
        "files.recycle" => Task.FromResult(Recycle(p["paths"])),
        "recyclebin.empty" => Task.FromResult(EmptyRecycleBin()),
        "software.uninstall" => Uninstall(p["key"], ct),
        "software.uninstallStoreApp" => RemoveAppx(p["package"], ct),
        "defender.quickScan" => MpCmd(new[] { "-Scan", "-ScanType", "1" }, TimeSpan.FromMinutes(60), ct),
        "defender.fullScan" => MpCmd(new[] { "-Scan", "-ScanType", "2" }, TimeSpan.FromHours(6), ct),
        "defender.updateSignatures" => MpCmd(new[] { "-SignatureUpdate" }, TimeSpan.FromMinutes(15), ct),
        "firewall.enable" => Ps($"Set-NetFirewallProfile -Profile {p["profile"]} -Enabled True", ct),
        "restorepoint.create" => CreateRestorePoint(ct),
        "restore.enableProtection" => Ps($"Enable-ComputerRestore -Drive {PowerShell.Quote(p["drive"].ToUpperInvariant() + ":\\")}", ct),
        "repair.sfc" => Run(ProcessRunner.System32("sfc.exe"), new[] { "/scannow" }, TimeSpan.FromMinutes(60), ct, Encoding.Unicode),
        "repair.dismScan" => Run(ProcessRunner.System32("dism.exe"), new[] { "/English", "/Online", "/Cleanup-Image", "/ScanHealth" }, TimeSpan.FromMinutes(60), ct),
        "repair.dismRestore" => Run(ProcessRunner.System32("dism.exe"), new[] { "/English", "/Online", "/Cleanup-Image", "/RestoreHealth" }, TimeSpan.FromMinutes(120), ct),
        "repair.chkdskScan" => ChkdskScan(p["drive"], ct),
        "repair.chkdskSchedule" => Run(ProcessRunner.System32("fsutil.exe"), new[] { "dirty", "set", p["drive"].ToUpperInvariant() + ":" }, TimeSpan.FromMinutes(1), ct),
        "repair.windowsUpdateReset" => WindowsUpdateReset(ct),
        "repair.spoolerClear" => SpoolerClear(ct),
        "repair.spoolerRestart" => RestartService("Spooler", ct),
        "net.flushDns" => Run(ProcessRunner.System32("ipconfig.exe"), new[] { "/flushdns" }, TimeSpan.FromMinutes(1), ct),
        "net.renewIp" => RenewIp(ct),
        "net.resetWinsock" => ResetWinsock(ct),
        "service.restart" => RestartService(p["name"], ct),
        "schedule.create" => TaskSchedulerService.CreateAsync(p["frequency"], p["time"], p.GetValueOrDefault("mode") ?? "Quick", ct),
        "schedule.delete" => TaskSchedulerService.DeleteWithBackupAsync(p["frequency"], ct),
        _ => Task.FromResult(ActionResult.Fail($"No executor for '{id}'.")),
    };

    // ------------------------------------------------------------------ Startup
    sealed record StartupUndo(string Source, string Hive, string ApprovedKey, string Name, string? PreviousValue, string? TaskPath, bool PreviouslyEnabled);

    static (RegistryHive Hive, string Sub, string ExpectedLocation)? StartupTarget(StartupSource source) => source switch
    {
        StartupSource.RegistryRunUser => (RegistryHive.CurrentUser, "Run", $@"HKCU\{StartupCollector.RunPath}"),
        StartupSource.RegistryRunMachine => (RegistryHive.LocalMachine, "Run", $@"HKLM\{StartupCollector.RunPath}"),
        StartupSource.RegistryRunMachine32 => (RegistryHive.LocalMachine, "Run32", @"HKLM\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run"),
        StartupSource.StartupFolderUser => (RegistryHive.CurrentUser, "StartupFolder", StartupCollector.UserStartupFolder),
        StartupSource.StartupFolderCommon => (RegistryHive.LocalMachine, "StartupFolder", StartupCollector.CommonStartupFolder),
        _ => null,
    };

    static ActionResult SetStartup(IReadOnlyDictionary<string, string> p, bool enable)
    {
        var source = Enum.Parse<StartupSource>(p["source"]);
        var name = p["name"];
        if (source == StartupSource.ScheduledTask)
        {
            var location = p["location"];
            if (location.StartsWith(@"\Microsoft\", StringComparison.OrdinalIgnoreCase)) return ActionResult.Fail("Windows system tasks are not modified.");
            var tn = location.TrimEnd('\\') + "\\" + name;
            var r = ProcessRunner.RunAsync(ProcessRunner.System32("schtasks.exe"), new[] { "/Change", "/TN", tn, enable ? "/ENABLE" : "/DISABLE" }, TimeSpan.FromMinutes(1), CancellationToken.None).GetAwaiter().GetResult();
            if (r.ExitCode != 0) return ActionResult.Fail(Trim(r.StdErr + r.StdOut), exit: r.ExitCode);
            return ActionResult.Ok($"Task {tn} {(enable ? "enabled" : "disabled")}.", JsonSerializer.Serialize(new StartupUndo(source.ToString(), "TASK", "", name, null, tn, !enable)));
        }

        if (StartupTarget(source) is not { } t) return ActionResult.Fail("Unsupported startup source.");
        if (!string.Equals(p["location"].TrimEnd('\\'), t.ExpectedLocation.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return ActionResult.Fail("Location does not match the startup source.");

        // Confirm the item exists right now.
        bool exists;
        if (source is StartupSource.StartupFolderUser or StartupSource.StartupFolderCommon)
            exists = !name.Contains('\\') && File.Exists(Path.Combine(t.ExpectedLocation, name));
        else
        {
            using var baseKey = RegistryKey.OpenBaseKey(t.Hive, source == StartupSource.RegistryRunMachine32 ? RegistryView.Registry32 : RegistryView.Registry64);
            using var run = baseKey.OpenSubKey(StartupCollector.RunPath);
            exists = run?.GetValueNames().Contains(name, StringComparer.OrdinalIgnoreCase) == true;
        }
        if (!exists) return ActionResult.Fail("The startup item no longer exists.");

        var approvedKey = $@"{StartupCollector.ApprovedBase}\{t.Sub}";
        using var root = RegistryKey.OpenBaseKey(t.Hive, RegistryView.Registry64);
        using var key = root.CreateSubKey(approvedKey, writable: true);
        var previous = key.GetValue(name) as byte[];
        var data = new byte[12];
        data[0] = enable ? (byte)0x02 : (byte)0x03;
        if (!enable) BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(data, 4);
        key.SetValue(name, data, RegistryValueKind.Binary);
        var hive = t.Hive == RegistryHive.CurrentUser ? "HKCU" : "HKLM";
        return ActionResult.Ok($"{hive}\\{approvedKey}\\{name} = {BitConverter.ToString(data, 0, 4)}…",
            JsonSerializer.Serialize(new StartupUndo(source.ToString(), hive, approvedKey, name, previous is null ? null : Convert.ToBase64String(previous), null, StartupCollector.IsApproved(null, name) && (previous is null || (previous[0] & 1) == 0))));
    }

    static ActionResult UndoStartup(string state)
    {
        var u = JsonSerializer.Deserialize<StartupUndo>(state)!;
        if (u.Hive == "TASK")
        {
            if (u.TaskPath is null || u.TaskPath.StartsWith(@"\Microsoft\", StringComparison.OrdinalIgnoreCase)) return ActionResult.Fail("Invalid task.");
            var r = ProcessRunner.RunAsync(ProcessRunner.System32("schtasks.exe"), new[] { "/Change", "/TN", u.TaskPath, u.PreviouslyEnabled ? "/ENABLE" : "/DISABLE" }, TimeSpan.FromMinutes(1), CancellationToken.None).GetAwaiter().GetResult();
            return r.ExitCode == 0 ? ActionResult.Ok($"Task {u.TaskPath} restored.") : ActionResult.Fail(Trim(r.StdErr + r.StdOut), exit: r.ExitCode);
        }
        if (!u.ApprovedKey.StartsWith(StartupCollector.ApprovedBase + "\\", StringComparison.Ordinal) || u.ApprovedKey.Contains("..")) return ActionResult.Fail("Invalid undo state.");
        using var root = RegistryKey.OpenBaseKey(u.Hive == "HKLM" ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, RegistryView.Registry64);
        using var key = root.CreateSubKey(u.ApprovedKey, writable: true);
        if (u.PreviousValue is null) key.DeleteValue(u.Name, throwOnMissingValue: false);
        else key.SetValue(u.Name, Convert.FromBase64String(u.PreviousValue), RegistryValueKind.Binary);
        return ActionResult.Ok($"{u.Hive}\\{u.ApprovedKey}\\{u.Name} restored to its original value.");
    }

    // ------------------------------------------------------------------ Services
    sealed record ServiceUndo(string Name, string StartType);

    static async Task<ActionResult> SetServiceStartType(string name, string startType, CancellationToken ct, bool captureUndo = true)
    {
        if (ActionCatalog.ProtectedServices.Contains(name)) return ActionResult.Fail("Protected service.");
        string previous;
        using (var sc = new ServiceController(name))
        {
            var delayed = Env.Reg(Registry.LocalMachine, $@"SYSTEM\CurrentControlSet\Services\{name}", "DelayedAutostart") is int d && d == 1;
            previous = sc.StartType switch { ServiceStartMode.Automatic => delayed ? "AutomaticDelayed" : "Automatic", ServiceStartMode.Manual => "Manual", ServiceStartMode.Disabled => "Disabled", var o => o.ToString() };
        }
        var arg = startType switch { "Automatic" => "auto", "AutomaticDelayed" => "delayed-auto", "Manual" => "demand", "Disabled" => "disabled", _ => throw new ArgumentException("startType") };
        var r = await ProcessRunner.RunAsync(ProcessRunner.System32("sc.exe"), new[] { "config", name, "start=", arg }, TimeSpan.FromMinutes(1), ct);
        if (r.ExitCode != 0) return ActionResult.Fail(Trim(r.StdOut + r.StdErr), exit: r.ExitCode);
        return ActionResult.Ok($"{name}: {previous} → {startType}", captureUndo ? JsonSerializer.Serialize(new ServiceUndo(name, previous)) : null);
    }

    static async Task<ActionResult> RestartService(string name, CancellationToken ct)
    {
        using var sc = new ServiceController(name);
        var log = new StringBuilder();
        if (sc.Status is ServiceControllerStatus.Running or ServiceControllerStatus.StartPending)
        {
            if (!sc.CanStop) return ActionResult.Fail($"Service {name} cannot be stopped/restarted.");
            sc.Stop();
            await WaitStatus(sc, ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(60), ct);
            log.AppendLine($"{name} stopped.");
        }
        sc.Start();
        await WaitStatus(sc, ServiceControllerStatus.Running, TimeSpan.FromSeconds(60), ct);
        log.AppendLine($"{name} started.");
        return ActionResult.Ok(log.ToString());
    }

    static async Task WaitStatus(ServiceController sc, ServiceControllerStatus status, TimeSpan timeout, CancellationToken ct)
    {
        var until = DateTime.UtcNow + timeout;
        while (true)
        {
            sc.Refresh();
            if (sc.Status == status) return;
            if (DateTime.UtcNow > until) throw new System.TimeoutException($"Service {sc.ServiceName} did not reach {status}.");
            await Task.Delay(500, ct);
        }
    }

    // ------------------------------------------------------------------ Storage
    static async Task<ActionResult> CleanCategory(CleanupKind kind, CancellationToken ct)
    {
        var def = CleanupDefinitions.Get(kind);
        if (def.IsPersonal) return ActionResult.Fail("Personal files are never deleted by category – select individual files (they go to the Recycle Bin).");
        if (kind == CleanupKind.DeliveryOptimization)
        {
            var r = await PowerShell.RunAsync("Delete-DeliveryOptimizationCache -Force", TimeSpan.FromMinutes(10), ct);
            return r.ExitCode == 0 ? ActionResult.Ok("Delivery Optimization cache cleared via Delete-DeliveryOptimizationCache.") : ActionResult.Fail(Trim(r.StdErr), exit: r.ExitCode);
        }
        var stopped = new List<string>();
        try
        {
            if (kind == CleanupKind.WindowsUpdateCache)
                foreach (var svc in new[] { "wuauserv", "bits" })
                {
                    using var sc = new ServiceController(svc);
                    if (sc.Status != ServiceControllerStatus.Stopped) { sc.Stop(); await WaitStatus(sc, ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(60), ct); stopped.Add(svc); }
                }
            ulong freed = 0; int deleted = 0, skipped = 0;
            foreach (var root in def.Roots().Where(Directory.Exists))
            {
                foreach (var file in SafeEnumerate(root, def.Recurse))
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        var fi = new FileInfo(file);
                        if (!def.Filter(fi)) continue;
                        if ((fi.Attributes & (FileAttributes.ReparsePoint | FileAttributes.System)) != 0) { skipped++; continue; }
                        var len = (ulong)fi.Length;
                        if (fi.IsReadOnly) fi.IsReadOnly = false;
                        fi.Delete();
                        freed += len; deleted++;
                    }
                    catch (IOException) { skipped++; }          // locked / in use
                    catch (UnauthorizedAccessException) { skipped++; }
                }
                if (def.Recurse) RemoveEmptyDirectories(root);
            }
            return ActionResult.Ok($"{deleted} files removed, {skipped} skipped (in use or protected).", freed: freed);
        }
        finally
        {
            foreach (var svc in stopped)
                try { using var sc = new ServiceController(svc); sc.Start(); } catch (Exception ex) { Log.Error($"Restart {svc}", ex); }
        }
    }

    /// <summary>Enumerates files without following junctions/symlinks, so a link inside a cache folder can never redirect deletion elsewhere.</summary>
    internal static IEnumerable<string> SafeEnumerate(string root, bool recurse)
    {
        var stack = new Stack<string>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var dir = stack.Pop();
            string[] files = Array.Empty<string>(), dirs = Array.Empty<string>();
            try { files = Directory.GetFiles(dir); if (recurse) dirs = Directory.GetDirectories(dir); } catch { }
            foreach (var f in files) yield return f;
            foreach (var d in dirs)
            {
                try { if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) continue; } catch { continue; }
                stack.Push(d);
            }
        }
    }

    static void RemoveEmptyDirectories(string root)
    {
        try
        {
            foreach (var d in Directory.GetDirectories(root))
            {
                if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) continue;
                RemoveEmptyDirectories(d);
                try { if (!Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d); } catch { }
            }
        }
        catch { }
    }

    static ActionResult Recycle(string pathList)
    {
        var paths = pathList.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var existing = new List<string>(); ulong size = 0;
        foreach (var p in paths)
        {
            if (!PathGuard.Check(p).Ok) return ActionResult.Fail($"Protected path rejected: {p}");
            if (File.Exists(p)) { existing.Add(p); size += (ulong)new FileInfo(p).Length; }
        }
        if (existing.Count == 0) return ActionResult.Fail("None of the selected files exist anymore.");
        var rc = NativeMethods.SendToRecycleBin(existing);
        if (rc != 0) return ActionResult.Fail($"The shell could not move the files to the Recycle Bin (code 0x{rc:X}).");
        var moved = existing.Where(p => !File.Exists(p)).ToList();
        return ActionResult.Ok($"{moved.Count} of {existing.Count} file(s) moved to the Recycle Bin. Space is released when the Recycle Bin is emptied.", JsonSerializer.Serialize(moved));
    }

    static async Task<ActionResult> RestoreFromRecycleBin(List<string> paths, CancellationToken ct)
    {
        // Shell.Application: for each item in the Recycle Bin whose original path matches, MoveHere() into its original folder restores it.
        var list = string.Join(",", paths.Where(p => PathGuard.Check(p).Ok).Select(PowerShell.Quote));
        if (list.Length == 0) return ActionResult.Fail("Nothing to restore.");
        var script = $$"""
            $targets = @({{list}}); $sh = New-Object -ComObject Shell.Application; $bin = $sh.Namespace(10); $restored = 0
            foreach ($it in @($bin.Items())) {
              $orig = Join-Path ($it.ExtendedProperty('System.Recycle.DeletedFrom')) $it.Name
              if ($targets -contains $orig -and -not (Test-Path -LiteralPath $orig)) { $sh.Namespace((Split-Path $orig)).MoveHere($it, 0x14); $restored++ } }
            "$restored"
            """;
        var r = await PowerShell.RunAsync(script, TimeSpan.FromMinutes(10), ct);
        var ok = paths.Count(File.Exists);
        return ok > 0 ? ActionResult.Ok($"{ok} of {paths.Count} file(s) restored from the Recycle Bin.") : ActionResult.Fail("Files were not found in the Recycle Bin (it may have been emptied). " + Trim(r.StdErr));
    }

    static ActionResult EmptyRecycleBin()
    {
        var info = new NativeMethods.SHQUERYRBINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.SHQUERYRBINFO>() };
        NativeMethods.SHQueryRecycleBin(null, ref info);
        var hr = NativeMethods.SHEmptyRecycleBin(IntPtr.Zero, null, 0x1 | 0x2 | 0x4);
        return hr is 0 or unchecked((int)0x8000FFFF) // E_UNEXPECTED is returned when the bin is already empty
            ? ActionResult.Ok($"Recycle Bin emptied ({info.i64NumItems} items).", freed: (ulong)Math.Max(0, info.i64Size))
            : ActionResult.Fail($"SHEmptyRecycleBin failed (0x{hr:X8}).");
    }

    // ------------------------------------------------------------------ Software
    static async Task<ActionResult> Uninstall(string key, CancellationToken ct)
    {
        var (cmd, _, name) = SoftwareCollector.ResolveKey(key);
        if (string.IsNullOrWhiteSpace(cmd)) return ActionResult.Fail("The program's registered uninstaller was not found (it may already be removed).");
        string file, args;
        var m = System.Text.RegularExpressions.Regex.Match(cmd, @"msiexec(\.exe)?\s+.*?(\{[0-9A-Fa-f\-]{36}\})", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (m.Success) { file = ProcessRunner.System32("msiexec.exe"); args = $"/X{m.Groups[2].Value}"; }
        else
        {
            file = Env.ExtractExecutable(cmd) ?? "";
            if (!File.Exists(file)) return ActionResult.Fail($"Uninstaller not found: {file}");
            var expanded = Environment.ExpandEnvironmentVariables(cmd.Trim());
            args = expanded.StartsWith('"') ? expanded[(expanded.IndexOf('"', 1) + 1)..].Trim() : expanded[Math.Min(expanded.Length, file.Length)..].Trim();
        }
        // The vendor's own uninstaller UI is shown to the user (official uninstall path only; no forced/silent removal).
        using var p = Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = true })!;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromMinutes(30));
        await p.WaitForExitAsync(cts.Token);
        await Task.Delay(1500, ct);
        var still = SoftwareCollector.ResolveKey(key).Uninstall is not null;
        return still
            ? new ActionResult { Status = ActionStatus.Succeeded, Output = $"The uninstaller for '{name}' finished (exit {p.ExitCode}), but the program is still registered – the uninstall may have been cancelled or may complete after restart.", ExitCode = p.ExitCode }
            : ActionResult.Ok($"'{name}' was uninstalled by its official uninstaller.");
    }

    static async Task<ActionResult> RemoveAppx(string package, CancellationToken ct)
    {
        var r = await PowerShell.RunAsync($"$p = Get-AppxPackage | Where-Object PackageFullName -eq {PowerShell.Quote(package)}; if (-not $p) {{ throw 'Package not found' }}; $p.PackageFamilyName; Remove-AppxPackage -Package $p.PackageFullName", TimeSpan.FromMinutes(5), ct);
        if (r.ExitCode != 0) return ActionResult.Fail(Trim(r.StdErr), exit: r.ExitCode);
        var family = r.StdOut.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? "";
        return ActionResult.Ok($"Removed {package}.", family);
    }

    static ActionResult OpenStorePage(string family)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(family, @"^[A-Za-z0-9._\-]{3,256}$")) return ActionResult.Fail("Invalid package family.");
        Process.Start(new ProcessStartInfo($"ms-windows-store://pdp/?PFN={family}") { UseShellExecute = true });
        return ActionResult.Ok("The Microsoft Store page was opened so the app can be reinstalled.");
    }

    // ------------------------------------------------------------------ Security / backup
    static async Task<ActionResult> MpCmd(string[] args, TimeSpan timeout, CancellationToken ct)
    {
        var exe = MpCmdRunPath();
        if (exe is null) return ActionResult.Fail("Microsoft Defender command-line tool (MpCmdRun.exe) was not found.");
        return await Run(exe, args, timeout, ct);
    }

    static string? MpCmdRunPath()
    {
        try
        {
            var platform = Path.Combine(Env.ProgramData, @"Microsoft\Windows Defender\Platform");
            var latest = Directory.Exists(platform) ? Directory.GetDirectories(platform).OrderByDescending(d => Version.TryParse(Path.GetFileName(d).Split('-')[0], out var v) ? v : new Version()).Select(d => Path.Combine(d, "MpCmdRun.exe")).FirstOrDefault(File.Exists) : null;
            if (latest is not null) return latest;
        }
        catch { }
        var classic = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Windows Defender\MpCmdRun.exe");
        return File.Exists(classic) ? classic : null;
    }

    static async Task<ActionResult> CreateRestorePoint(CancellationToken ct)
    {
        const string script = """
            $before = @(Get-ComputerRestorePoint -ErrorAction SilentlyContinue) | Sort-Object SequenceNumber | Select-Object -Last 1
            Checkpoint-Computer -Description 'SY PC Optimizer' -RestorePointType MODIFY_SETTINGS
            $after = @(Get-ComputerRestorePoint) | Sort-Object SequenceNumber | Select-Object -Last 1
            if ($after -and (-not $before -or $after.SequenceNumber -gt $before.SequenceNumber)) { "CREATED $($after.SequenceNumber)" }
            elseif ($after) { "RECENT $($after.SequenceNumber) $([Management.ManagementDateTimeConverter]::ToDateTime($after.CreationTime).ToString('o'))" } else { "NONE" }
            """;
        var r = await PowerShell.RunAsync(script, TimeSpan.FromMinutes(10), ct);
        var outp = r.StdOut.Trim();
        if (outp.StartsWith("CREATED", StringComparison.Ordinal)) return ActionResult.Ok($"Restore point #{outp[8..]} created.");
        if (outp.StartsWith("RECENT", StringComparison.Ordinal))
        {
            var parts = outp.Split(' ');
            if (parts.Length >= 3 && DateTime.TryParse(parts[2], null, System.Globalization.DateTimeStyles.RoundtripKind, out var when) && DateTime.Now - when < TimeSpan.FromHours(24))
                return ActionResult.Ok($"Windows allows one restore point per 24 hours; the existing restore point #{parts[1]} from {when:g} will be used.");
        }
        return ActionResult.Fail("A restore point could not be created. System Protection may be off for the system drive. " + Trim(r.StdErr), exit: r.ExitCode);
    }

    // ------------------------------------------------------------------ Repair
    static async Task<ActionResult> ChkdskScan(string drive, CancellationToken ct)
    {
        var r = await ProcessRunner.RunAsync(ProcessRunner.System32("chkdsk.exe"), new[] { drive.ToUpperInvariant() + ":" }, TimeSpan.FromMinutes(90), ct);
        var meaning = r.ExitCode switch { 0 => "No errors were found.", 1 => "Errors were found and fixed.", 2 => "Disk cleanup was performed (no errors).", 3 => "Errors were found – a repair (CHKDSK /F at next boot) is recommended.", _ => "CHKDSK could not complete the check." };
        return r.ExitCode is 0 or 1 or 2 ? ActionResult.Ok(meaning + "\n" + Tail(r.StdOut)) with { ExitCode = r.ExitCode } : ActionResult.Fail(meaning, Tail(r.StdOut), r.ExitCode);
    }

    sealed record WuUndo(string SoftwareDistributionBackup, string? CatrootBackup);

    static async Task<ActionResult> WindowsUpdateReset(CancellationToken ct)
    {
        var services = new[] { "wuauserv", "bits", "cryptsvc" };
        var log = new StringBuilder();
        var stamp = DateTime.Now.ToString("yyyyMMddHHmmss");
        var sd = Path.Combine(Env.WindowsDir, "SoftwareDistribution");
        var cr = Path.Combine(Env.WindowsDir, @"System32\catroot2");
        string? sdBak = null, crBak = null;
        try
        {
            foreach (var svc in services) await StopIfRunning(svc, log, ct);
            if (Directory.Exists(sd)) { sdBak = sd + ".bak-" + stamp; Directory.Move(sd, sdBak); log.AppendLine($"Renamed {sd} → {sdBak}"); }
            try { if (Directory.Exists(cr)) { crBak = cr + ".bak-" + stamp; Directory.Move(cr, crBak); log.AppendLine($"Renamed {cr} → {crBak}"); } }
            catch (IOException ex) { log.AppendLine($"catroot2 skipped (in use): {ex.Message}"); crBak = null; }
        }
        finally
        {
            foreach (var svc in services.Reverse())
                try { using var sc = new ServiceController(svc); if (sc.Status == ServiceControllerStatus.Stopped && sc.StartType != ServiceStartMode.Disabled) { sc.Start(); log.AppendLine($"{svc} started."); } }
                catch (Exception ex) { log.AppendLine($"{svc} start: {ex.Message}"); }
        }
        if (sdBak is null) return ActionResult.Fail("SoftwareDistribution folder not found.", log.ToString());
        return ActionResult.Ok(log.ToString(), JsonSerializer.Serialize(new WuUndo(sdBak, crBak)));
    }

    static async Task<ActionResult> UndoWindowsUpdateReset(WuUndo u, CancellationToken ct)
    {
        var sd = Path.Combine(Env.WindowsDir, "SoftwareDistribution");
        if (!u.SoftwareDistributionBackup.StartsWith(sd + ".bak-", StringComparison.OrdinalIgnoreCase) || !Directory.Exists(u.SoftwareDistributionBackup)) return ActionResult.Fail("The backup folder no longer exists.");
        var log = new StringBuilder();
        foreach (var svc in new[] { "wuauserv", "bits" }) await StopIfRunning(svc, log, ct);
        try
        {
            if (Directory.Exists(sd)) Directory.Move(sd, sd + ".new-" + DateTime.Now.ToString("yyyyMMddHHmmss"));
            Directory.Move(u.SoftwareDistributionBackup, sd);
            log.AppendLine("SoftwareDistribution restored from backup.");
        }
        finally { foreach (var svc in new[] { "bits", "wuauserv" }) try { using var sc = new ServiceController(svc); sc.Start(); } catch { } }
        return ActionResult.Ok(log.ToString());
    }

    static async Task StopIfRunning(string svc, StringBuilder log, CancellationToken ct)
    {
        using var sc = new ServiceController(svc);
        if (sc.Status == ServiceControllerStatus.Stopped) return;
        sc.Stop();
        await WaitStatus(sc, ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(90), ct);
        log.AppendLine($"{svc} stopped.");
    }

    static async Task<ActionResult> SpoolerClear(CancellationToken ct)
    {
        var log = new StringBuilder();
        await StopIfRunning("Spooler", log, ct);
        var dir = Path.Combine(Env.WindowsDir, @"System32\spool\PRINTERS");
        int n = 0;
        try
        {
            foreach (var f in Directory.Exists(dir) ? Directory.GetFiles(dir) : Array.Empty<string>())
                try { File.Delete(f); n++; } catch (Exception ex) { log.AppendLine($"Skipped {Path.GetFileName(f)}: {ex.Message}"); }
        }
        finally
        {
            using var sc = new ServiceController("Spooler");
            sc.Start();
            await WaitStatus(sc, ServiceControllerStatus.Running, TimeSpan.FromSeconds(60), ct);
            log.AppendLine("Spooler started.");
        }
        return ActionResult.Ok($"{n} pending print job file(s) removed.\n{log}");
    }

    static async Task<ActionResult> RenewIp(CancellationToken ct)
    {
        var a = await ProcessRunner.RunAsync(ProcessRunner.System32("ipconfig.exe"), new[] { "/release" }, TimeSpan.FromMinutes(1), ct);
        var b = await ProcessRunner.RunAsync(ProcessRunner.System32("ipconfig.exe"), new[] { "/renew" }, TimeSpan.FromMinutes(2), ct);
        return b.ExitCode == 0 ? ActionResult.Ok(Tail(b.StdOut)) : ActionResult.Fail("IP renewal failed – check the network cable/Wi-Fi and router.", Tail(a.StdOut + b.StdOut + b.StdErr), b.ExitCode);
    }

    static async Task<ActionResult> ResetWinsock(CancellationToken ct)
    {
        var a = await ProcessRunner.RunAsync(ProcessRunner.System32("netsh.exe"), new[] { "winsock", "reset" }, TimeSpan.FromMinutes(2), ct);
        if (a.ExitCode != 0) return ActionResult.Fail("netsh winsock reset failed.", Tail(a.StdOut + a.StdErr), a.ExitCode);
        var b = await ProcessRunner.RunAsync(ProcessRunner.System32("netsh.exe"), new[] { "int", "ip", "reset" }, TimeSpan.FromMinutes(2), ct);
        return ActionResult.Ok("Winsock and TCP/IP stack reset. Restart the computer to complete.\n" + Tail(a.StdOut + b.StdOut));
    }

    // ------------------------------------------------------------------ helpers
    static async Task<ActionResult> Run(string exe, string[] args, TimeSpan timeout, CancellationToken ct, Encoding? enc = null)
    {
        var r = await ProcessRunner.RunAsync(exe, args, timeout, ct, enc);
        if (r.TimedOut) return ActionResult.Fail($"Timed out after {timeout.TotalMinutes:0} minutes.", Tail(r.StdOut));
        return r.ExitCode == 0 ? ActionResult.Ok(Tail(Clean(r.StdOut))) with { ExitCode = 0 } : ActionResult.Fail($"Exit code {r.ExitCode}", Tail(Clean(r.StdOut + r.StdErr)), r.ExitCode);
    }

    static async Task<ActionResult> Ps(string script, CancellationToken ct)
    {
        var r = await PowerShell.RunAsync(script, TimeSpan.FromMinutes(5), ct);
        return r.ExitCode == 0 ? ActionResult.Ok(Tail(r.StdOut)) : ActionResult.Fail(Trim(r.StdErr), exit: r.ExitCode);
    }

    static string Clean(string s) => s.Replace("\0", "").Replace("\r", "");
    static string Trim(string s) => s.Trim() is { Length: > 2000 } t ? t[..2000] : s.Trim();
    static string Tail(string s, int lines = 40) => string.Join('\n', Clean(s).Split('\n').Where(l => l.Trim().Length > 0).TakeLast(lines));
}
