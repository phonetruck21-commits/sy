using System.Globalization;
using Microsoft.Win32;
using SY.Optimizer.Core.Models;
using SY.Optimizer.Core.Snapshot;
using SY.Optimizer.Windows.Infrastructure;
using SY.Optimizer.Windows.Native;

namespace SY.Optimizer.Windows.Collectors;

public static class SoftwareCollector
{
    public const string UninstallPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    public static async Task CollectAsync(SystemSnapshot s, ScanContext ctx)
    {
        var list = new List<InstalledProgram>();
        ReadUninstall(list, Registry.LocalMachine, RegistryView.Registry64, "HKLM64", "Machine", true);
        ReadUninstall(list, Registry.LocalMachine, RegistryView.Registry32, "HKLM32", "Machine", false);
        ReadUninstall(list, Registry.CurrentUser, RegistryView.Default, "HKCU", "User", Environment.Is64BitOperatingSystem);

        // Same product registered in multiple views – keep one.
        list = list.GroupBy(p => (p.Name.ToLowerInvariant(), p.Version)).Select(g => g.First()).ToList();

        var usage = ReadUserAssist();
        foreach (var p in list) MatchUsage(p, usage);

        if (ctx.Deep)
            foreach (var p in list.Where(p => p.MainExecutable is not null))
            {
                ctx.Token.ThrowIfCancellationRequested();
                (p.Signature, p.Signer) = Authenticode.Check(p.MainExecutable);
            }

        try { list.AddRange(await ReadStoreAppsAsync(ctx.Token)); }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { s.Gap(ModuleKind.Software, "Store apps", $"רשימת אפליקציות Store לא זמינה ({ex.GetType().Name})", $"Store app list unavailable ({ex.GetType().Name})"); }

        if (usage.Count == 0) s.Gap(ModuleKind.Software, "Last used", "נתוני 'שימוש אחרון' אינם זמינים (UserAssist ריק או מושבת)", "'Last used' data is unavailable (UserAssist empty or disabled)");
        s.Programs = list.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    static void ReadUninstall(List<InstalledProgram> list, RegistryKey hive, RegistryView view, string tag, string scope, bool is64)
    {
        try
        {
            using var root = RegistryKey.OpenBaseKey(hive == Registry.LocalMachine ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, view);
            using var key = root.OpenSubKey(UninstallPath);
            if (key is null) return;
            foreach (var sub in key.GetSubKeyNames())
            {
                using var k = key.OpenSubKey(sub);
                if (k is null) continue;
                var name = (k.GetValue("DisplayName") as string)?.Trim();
                if (string.IsNullOrEmpty(name)) continue;
                if (Convert.ToInt32(k.GetValue("SystemComponent") ?? 0) == 1) continue;
                if (k.GetValue("ParentKeyName") is string) continue;          // updates/patches of another product
                if ((k.GetValue("ReleaseType") as string) is "Update" or "Hotfix" or "Security Update") continue;
                var uninstall = k.GetValue("UninstallString") as string;
                if (string.IsNullOrWhiteSpace(uninstall)) continue;
                var icon = (k.GetValue("DisplayIcon") as string)?.Trim('"');
                if (icon is not null && icon.LastIndexOf(',') is var c and > 2) icon = icon[..c].Trim('"');
                string? exe = icon is not null && icon.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(icon) && !Path.GetFileName(icon).StartsWith("unins", StringComparison.OrdinalIgnoreCase) ? icon : null;
                var loc = (k.GetValue("InstallLocation") as string)?.Trim('"', ' ');
                list.Add(new InstalledProgram
                {
                    Key = $"{tag}\\{sub}", Name = name, Publisher = (k.GetValue("Publisher") as string)?.Trim(), Version = (k.GetValue("DisplayVersion") as string)?.Trim(),
                    SizeBytes = k.GetValue("EstimatedSize") is int kb && kb > 0 ? (ulong)kb * 1024 : null,
                    InstallDate = ParseDate(k.GetValue("InstallDate") as string), InstallLocation = string.IsNullOrEmpty(loc) ? null : loc,
                    UninstallString = uninstall, QuietUninstallString = k.GetValue("QuietUninstallString") as string, MainExecutable = exe,
                    Is64Bit = is64, Scope = scope,
                });
            }
        }
        catch { }
    }

    static DateTime? ParseDate(string? v) => v is not null && DateTime.TryParseExact(v.Trim(), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    /// <summary>Resolves a key produced by this collector ("HKLM64\sub") back to its registry values. Used by the executor to re-read the uninstall command instead of trusting UI data.</summary>
    public static (string? Uninstall, string? Quiet, string? Name) ResolveKey(string key)
    {
        var parts = key.Split('\\', 2);
        if (parts.Length != 2 || parts[1].Contains("..") || parts[1].Contains('\\')) return default;
        var (hive, view) = parts[0] switch
        {
            "HKLM64" => (RegistryHive.LocalMachine, RegistryView.Registry64), "HKLM32" => (RegistryHive.LocalMachine, RegistryView.Registry32),
            "HKCU" => (RegistryHive.CurrentUser, RegistryView.Default), _ => ((RegistryHive)0, RegistryView.Default),
        };
        if (hive == 0) return default;
        using var root = RegistryKey.OpenBaseKey(hive, view);
        using var k = root.OpenSubKey($@"{UninstallPath}\{parts[1]}");
        return k is null ? default : (k.GetValue("UninstallString") as string, k.GetValue("QuietUninstallString") as string, k.GetValue("DisplayName") as string);
    }

    // ---- UserAssist (ROT13-encoded GUI launch history) ----
    static readonly Dictionary<string, Environment.SpecialFolder> KnownFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        ["{6D809377-6AF0-444B-8957-A3773F02200E}"] = Environment.SpecialFolder.ProgramFiles,
        ["{7C5A40EF-A0FB-4BFC-874A-C0F2E0B9FA8E}"] = Environment.SpecialFolder.ProgramFilesX86,
        ["{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}"] = Environment.SpecialFolder.System,
        ["{D65231B0-B2F1-4857-A4CE-A8E7C6EA7D27}"] = Environment.SpecialFolder.SystemX86,
        ["{F38BF404-1D43-42F2-9305-67DE0B28FC23}"] = Environment.SpecialFolder.Windows,
    };

    static Dictionary<string, DateTime> ReadUserAssist()
    {
        var result = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var ua = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist");
            if (ua is null) return result;
            foreach (var guid in ua.GetSubKeyNames())
            {
                using var count = ua.OpenSubKey($@"{guid}\Count");
                if (count is null) continue;
                foreach (var enc in count.GetValueNames())
                {
                    if (count.GetValue(enc) is not byte[] data || data.Length < 68) continue;
                    var ft = BitConverter.ToInt64(data, 60);
                    if (ft <= 0) continue;
                    DateTime when;
                    try { when = DateTime.FromFileTimeUtc(ft).ToLocalTime(); } catch { continue; }
                    var path = Rot13(enc);
                    if (path.Length > 38 && path[0] == '{' && KnownFolders.TryGetValue(path[..38], out var kf)) path = Environment.GetFolderPath(kf) + path[38..];
                    if (!path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!result.TryGetValue(path, out var prev) || prev < when) result[path] = when;
                }
            }
        }
        catch { }
        return result;
    }

    static string Rot13(string s) => string.Create(s.Length, s, (span, src) =>
    {
        for (int i = 0; i < src.Length; i++)
        {
            var c = src[i];
            span[i] = c switch { >= 'a' and <= 'z' => (char)('a' + (c - 'a' + 13) % 26), >= 'A' and <= 'Z' => (char)('A' + (c - 'A' + 13) % 26), _ => c };
        }
    });

    static void MatchUsage(InstalledProgram p, Dictionary<string, DateTime> usage)
    {
        if (usage.Count == 0) return;
        var dir = p.InstallLocation ?? (p.MainExecutable is not null ? Path.GetDirectoryName(p.MainExecutable) : null);
        if (string.IsNullOrEmpty(dir) || dir.Length < 8) return;
        dir = dir.TrimEnd('\\') + "\\";
        DateTime? last = null;
        foreach (var (path, when) in usage)
            if (path.StartsWith(dir, StringComparison.OrdinalIgnoreCase) && (last is null || when > last)) last = when;
        if (last is not null) { p.LastUsed = last; p.LastUsedSource = "UserAssist (GUI launches)"; }
    }

    static async Task<List<InstalledProgram>> ReadStoreAppsAsync(CancellationToken ct)
    {
        const string script = """
            Get-AppxPackage -ErrorAction Stop | Where-Object { -not $_.IsFramework -and -not $_.NonRemovable -and $_.SignatureKind -ne 'System' -and -not $_.IsResourcePackage } |
              Select-Object Name, PackageFullName, Publisher, @{n='Version';e={[string]$_.Version}}, InstallLocation, SignatureKind | ConvertTo-Json -Compress
            """;
        var json = await PowerShell.JsonAsync(script, TimeSpan.FromSeconds(60), ct);
        var result = new List<InstalledProgram>();
        foreach (var e in PowerShell.Items(json))
        {
            var full = e.Str("PackageFullName");
            var name = e.Str("Name");
            if (full is null || name is null) continue;
            var publisher = e.Str("Publisher");
            if (publisher is not null && publisher.StartsWith("CN=", StringComparison.Ordinal)) publisher = publisher[3..].Split(',')[0];
            result.Add(new InstalledProgram
            {
                Key = full, Name = name, Publisher = publisher, Version = e.Str("Version"), InstallLocation = e.Str("InstallLocation"),
                IsStoreApp = true, Scope = "User", Signature = SignatureState.Signed, Signer = e.Str("SignatureKind"),
                InstallDate = e.Str("InstallLocation") is { } loc && Directory.Exists(loc) ? Directory.GetCreationTime(loc) : null,
            });
        }
        return result;
    }
}
