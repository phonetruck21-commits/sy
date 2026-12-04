using System.Diagnostics;
using Microsoft.Win32;
using SY.Optimizer.Core.Knowledge;
using SY.Optimizer.Core.Models;
using SY.Optimizer.Core.Snapshot;
using SY.Optimizer.Windows.Infrastructure;
using SY.Optimizer.Windows.Native;

namespace SY.Optimizer.Windows.Collectors;

/// <summary>Enumerates auto-start locations and their enabled state (StartupApproved, same as Task Manager).</summary>
public static class StartupCollector
{
    public const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string ApprovedBase = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved";

    public static string UserStartupFolder => Environment.GetFolderPath(Environment.SpecialFolder.Startup);
    public static string CommonStartupFolder => Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup);

    public static async Task CollectAsync(SystemSnapshot s, ScanContext ctx)
    {
        var items = new List<StartupItem>();
        ReadRun(items, Registry.CurrentUser, RegistryView.Default, StartupSource.RegistryRunUser, RegistryHive.CurrentUser);
        ReadRun(items, null, RegistryView.Registry64, StartupSource.RegistryRunMachine, RegistryHive.LocalMachine);
        ReadRun(items, null, RegistryView.Registry32, StartupSource.RegistryRunMachine32, RegistryHive.LocalMachine);
        ReadFolder(items, UserStartupFolder, StartupSource.StartupFolderUser);
        ReadFolder(items, CommonStartupFolder, StartupSource.StartupFolderCommon);
        await ReadTasksAsync(items, s, ctx);

        foreach (var i in items)
        {
            i.ExecutablePath ??= Env.ExtractExecutable(i.Command);
            if (i.ExecutablePath is not null && !Path.IsPathRooted(i.ExecutablePath))
            {
                var sys = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), i.ExecutablePath);
                if (File.Exists(sys)) i.ExecutablePath = sys;
            }
            i.FileExists = i.ExecutablePath is null || File.Exists(i.ExecutablePath);
            if (i.FileExists && i.ExecutablePath is not null)
            {
                try { i.Publisher = FileVersionInfo.GetVersionInfo(i.ExecutablePath).CompanyName; } catch { }
                (i.Signature, i.Signer) = Authenticode.Check(i.ExecutablePath);
                i.Publisher ??= i.Signer;
            }
            var (cat, reason) = StartupKnowledge.Classify(i);
            i.Category = cat; i.CategoryReason = reason;
        }
        s.StartupItems = items;
    }

    static void ReadRun(List<StartupItem> items, RegistryKey? root, RegistryView view, StartupSource source, RegistryHive hive)
    {
        try
        {
            using var baseKey = root ?? RegistryKey.OpenBaseKey(hive, view);
            using var run = baseKey.OpenSubKey(RunPath);
            if (run is null) return;
            var approvedName = source == StartupSource.RegistryRunMachine32 ? "Run32" : "Run";
            using var approvedBase = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            using var approved = approvedBase.OpenSubKey($@"{ApprovedBase}\{approvedName}");
            foreach (var name in run.GetValueNames())
            {
                if (string.IsNullOrEmpty(name)) continue;
                var cmd = run.GetValue(name)?.ToString() ?? "";
                items.Add(new StartupItem { Source = source, Name = name, Location = $@"{(hive == RegistryHive.CurrentUser ? "HKCU" : "HKLM")}\{(source == StartupSource.RegistryRunMachine32 ? @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run" : RunPath)}", Command = cmd, Enabled = IsApproved(approved, name) });
            }
        }
        catch { }
    }

    static void ReadFolder(List<StartupItem> items, string folder, StartupSource source)
    {
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return;
        var hive = source == StartupSource.StartupFolderUser ? RegistryHive.CurrentUser : RegistryHive.LocalMachine;
        using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        using var approved = baseKey.OpenSubKey($@"{ApprovedBase}\StartupFolder");
        foreach (var file in Directory.EnumerateFiles(folder))
        {
            var fn = Path.GetFileName(file);
            if (fn.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
            var item = new StartupItem { Source = source, Name = fn, Location = folder, Command = file, Enabled = IsApproved(approved, fn) };
            if (fn.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && Shortcut.Resolve(file) is { } target)
            {
                item.Command = $"\"{target.Path}\" {target.Arguments}".Trim();
                item.ExecutablePath = target.Path;
            }
            else item.ExecutablePath = file;
            items.Add(item);
        }
    }

    /// <summary>StartupApproved binary value: first byte even (02/06) = enabled, odd (03/07) = disabled. Missing = enabled.</summary>
    public static bool IsApproved(RegistryKey? approved, string name) =>
        approved?.GetValue(name) is not byte[] { Length: > 0 } b || (b[0] & 1) == 0;

    static async Task ReadTasksAsync(List<StartupItem> items, SystemSnapshot s, ScanContext ctx)
    {
        const string script = """
            Get-ScheduledTask | Where-Object { $_.TaskPath -notlike '\Microsoft\*' -and ($_.Triggers | Where-Object { $_.CimClass.CimClassName -in 'MSFT_TaskLogonTrigger','MSFT_TaskBootTrigger' }) } |
              ForEach-Object { [pscustomobject]@{ Name=$_.TaskName; Path=$_.TaskPath; State=[string]$_.State; Author=$_.Author;
                Exec=($_.Actions | Where-Object { $_.Execute } | Select-Object -First 1).Execute; Args=($_.Actions | Where-Object { $_.Execute } | Select-Object -First 1).Arguments } } |
              ConvertTo-Json -Depth 3 -Compress
            """;
        var json = await PowerShell.JsonAsync(script, TimeSpan.FromSeconds(60), ctx.Token);
        if (json is null) { s.Gap(ModuleKind.Startup, "Scheduled tasks", "לא ניתן היה לקרוא משימות מתוזמנות", "Could not read scheduled tasks"); return; }
        foreach (var t in PowerShell.Items(json))
        {
            var exec = t.Str("Exec");
            if (exec is null) continue;
            var expanded = Environment.ExpandEnvironmentVariables(exec.Trim('"'));
            items.Add(new StartupItem
            {
                Source = StartupSource.ScheduledTask, Name = t.Str("Name") ?? "", Location = t.Str("Path") ?? "\\",
                Command = $"\"{expanded}\" {t.Str("Args")}".Trim(), ExecutablePath = expanded, Enabled = !string.Equals(t.Str("State"), "Disabled", StringComparison.OrdinalIgnoreCase),
                Publisher = t.Str("Author"),
            });
        }
    }
}

internal static class Shortcut
{
    public sealed record Target(string Path, string Arguments);

    public static Target? Resolve(string lnk)
    {
        try
        {
            var type = Type.GetTypeFromProgID("WScript.Shell");
            if (type is null) return null;
            dynamic shell = Activator.CreateInstance(type)!;
            try
            {
                dynamic sc = shell.CreateShortcut(lnk);
                string path = sc.TargetPath; string args = sc.Arguments;
                return string.IsNullOrWhiteSpace(path) ? null : new Target(path, args ?? "");
            }
            finally { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell); }
        }
        catch { return null; }
    }
}
