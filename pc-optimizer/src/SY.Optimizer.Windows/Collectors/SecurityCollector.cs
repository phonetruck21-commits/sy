using System.Diagnostics;
using System.Globalization;
using System.ServiceProcess;
using System.Text.Json;
using Microsoft.Win32;
using SY.Optimizer.Core.Knowledge;
using SY.Optimizer.Core.Models;
using SY.Optimizer.Core.Snapshot;
using SY.Optimizer.Windows.Infrastructure;
using SY.Optimizer.Windows.Native;

namespace SY.Optimizer.Windows.Collectors;

internal static class SecurityCollector
{
    public static async Task CollectAsync(SystemSnapshot s, ScanContext ctx)
    {
        var sec = new SecurityData();
        s.Security = sec;
        Defender(s, sec);
        ThirdPartyAv(s, sec);
        Firewall(s, sec);
        await Updates(s, sec, ctx);
        Policies(sec);
        Tpm(s, sec);
        BitLocker(s, sec);
        Accounts(s, sec);
        var names = ProcessNames();
        Connections(s, sec, names);
        if (ctx.Deep) Extensions(sec);
        RemoteTools(s, sec, names);
        SuspiciousProcesses(sec, ctx);
    }

    static int? Age(ManagementBaseObjectWrapper o, string n) => o.Int(n) is { } v and >= 0 and < 100000 ? v : null;

    static void Defender(SystemSnapshot s, SecurityData sec)
    {
        try
        {
            var st = Wmi.Query(@"root\Microsoft\Windows\Defender", "SELECT * FROM MSFT_MpComputerStatus").FirstOrDefault();
            if (st is null) { s.Gap(ModuleKind.Security, "Defender", "סטטוס Microsoft Defender לא זמין", "Microsoft Defender status unavailable"); return; }
            var w = new ManagementBaseObjectWrapper(st);
            var d = new DefenderStatus
            {
                ServiceEnabled = st.B("AMServiceEnabled"), AntivirusEnabled = st.B("AntivirusEnabled"), RealTimeProtection = st.B("RealTimeProtectionEnabled"),
                TamperProtected = st.B("IsTamperProtected"), SignatureAgeDays = Age(w, "AntivirusSignatureAge"), QuickScanAgeDays = Age(w, "QuickScanAge"), FullScanAgeDays = Age(w, "FullScanAge"),
                EngineVersion = st.S("AMEngineVersion"), SignatureVersion = st.S("AntivirusSignatureVersion"),
                IsPassiveMode = st.S("AMRunningMode") is { } mode ? !mode.Equals("Normal", StringComparison.OrdinalIgnoreCase) : null,
            };
            try
            {
                var since = DateTime.Now.AddDays(-30);
                d.RecentThreats = Wmi.Query(@"root\Microsoft\Windows\Defender", "SELECT InitialDetectionTime, ThreatStatusID FROM MSFT_MpThreatDetection")
                    .Count(t => t.D("InitialDetectionTime") is { } when && when >= since);
            }
            catch { }
            sec.Defender = d;
        }
        catch (Exception ex) { s.Gap(ModuleKind.Security, "Defender", $"סטטוס Microsoft Defender לא זמין ({ex.GetType().Name})", $"Microsoft Defender status unavailable ({ex.GetType().Name})"); }
    }

    static void ThirdPartyAv(SystemSnapshot s, SecurityData sec)
    {
        try
        {
            foreach (var av in Wmi.Query(@"root\SecurityCenter2", "SELECT displayName FROM AntiVirusProduct"))
                if (av.S("displayName") is { } n && !n.Contains("Defender", StringComparison.OrdinalIgnoreCase) && !sec.ThirdPartyAntivirus.Contains(n)) sec.ThirdPartyAntivirus.Add(n);
        }
        catch { s.Gap(ModuleKind.Security, "Security Center", "רשימת האנטי-וירוס ממרכז האבטחה אינה זמינה (קיים רק ב-Windows לקוח)", "Security Center antivirus list unavailable (client Windows only)"); }
    }

    static void Firewall(SystemSnapshot s, SecurityData sec)
    {
        const string basePath = @"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy";
        const string policyPath = @"SOFTWARE\Policies\Microsoft\WindowsFirewall";
        foreach (var (key, name) in new[] { ("DomainProfile", "Domain"), ("StandardProfile", "Private"), ("PublicProfile", "Public") })
        {
            var policy = Env.Reg(Registry.LocalMachine, $@"{policyPath}\{key}", "EnableFirewall");
            var local = Env.Reg(Registry.LocalMachine, $@"{basePath}\{key}", "EnableFirewall");
            var v = policy ?? local;
            if (v is int i) sec.Firewall.Add(new FirewallProfile(name, i != 0));
        }
        try
        {
            using var sc = new ServiceController("mpssvc");
            if (sc.Status != ServiceControllerStatus.Running) for (int i = 0; i < sec.Firewall.Count; i++) sec.Firewall[i] = sec.Firewall[i] with { Enabled = false };
        }
        catch { }
        if (sec.Firewall.Count == 0) s.Gap(ModuleKind.Security, "Firewall", "מצב חומת האש לא זמין", "Firewall state unavailable");
    }

    static async Task Updates(SystemSnapshot s, SecurityData sec, ScanContext ctx)
    {
        try
        {
            foreach (var q in Wmi.Query("SELECT HotFixID, InstalledOn FROM Win32_QuickFixEngineering"))
            {
                var raw = q.S("InstalledOn");
                if (raw is null) continue;
                if (DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) || DateTime.TryParse(raw, CultureInfo.CurrentCulture, DateTimeStyles.None, out d)
                    || (long.TryParse(raw, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var ft) && TryFileTime(ft, out d)))
                    if (d <= DateTime.Now.AddDays(1) && (sec.LastHotfixDate is null || d > sec.LastHotfixDate)) { sec.LastHotfixDate = d; sec.LastHotfixId = q.S("HotFixID"); }
            }
        }
        catch { }
        // Windows Update history (more accurate: includes cumulative updates that QFE may date oddly). Read-only COM query.
        const string script = """
            $s = New-Object -ComObject Microsoft.Update.Session; $h = $s.CreateUpdateSearcher(); $c = $h.GetTotalHistoryCount()
            if ($c -gt 0) { $h.QueryHistory(0, [Math]::Min($c, 100)) | Where-Object { $_.ResultCode -eq 2 -and $_.Operation -eq 1 } | Sort-Object Date -Descending | Select-Object -First 1 @{n='Date';e={$_.Date.ToString('o')}}, Title | ConvertTo-Json -Compress }
            """;
        var json = await PowerShell.JsonAsync(script, TimeSpan.FromSeconds(40), ctx.Token);
        foreach (var e in PowerShell.Items(json))
            if (e.Str("Date") is { } ds && DateTime.TryParse(ds, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var d) && (sec.LastHotfixDate is null || d.ToLocalTime() > sec.LastHotfixDate))
            { sec.LastHotfixDate = d.ToLocalTime(); sec.LastHotfixId = e.Str("Title"); }
        if (sec.LastHotfixDate is null) s.Gap(ModuleKind.Security, "Updates", "תאריך העדכון האחרון לא זמין", "Last update date unavailable");
        try { using var sc = new ServiceController("wuauserv"); sec.WindowsUpdateServiceState = $"{sc.Status}/{sc.StartType}"; } catch { }
    }

    static bool TryFileTime(long ft, out DateTime d) { try { d = DateTime.FromFileTime(ft); return true; } catch { d = default; return false; } }

    static void Policies(SecurityData sec)
    {
        if (Env.Reg(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "EnableLUA") is int lua) sec.UacEnabled = lua != 0;
        if (Env.Reg(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Terminal Server", "fDenyTSConnections") is int deny) sec.RdpEnabled = deny == 0;
        if (Env.Reg(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled") is int sb) sec.SecureBoot = sb != 0;
        else if (!Env.RegKeyExists(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\SecureBoot")) sec.SecureBoot = false; // legacy BIOS: no Secure Boot support
    }

    static void Tpm(SystemSnapshot s, SecurityData sec)
    {
        if (!s.IsElevated) { s.Gap(ModuleKind.Security, "TPM", "מצב TPM דורש הרשאות מנהל", "TPM state requires administrator rights"); return; }
        try
        {
            var t = Wmi.Query(@"root\cimv2\Security\MicrosoftTpm", "SELECT * FROM Win32_Tpm").FirstOrDefault();
            sec.Tpm = t is null ? new TpmInfo(false, null, null, null) : new TpmInfo(true, t.B("IsEnabled_InitialValue"), t.B("IsActivated_InitialValue"), t.S("SpecVersion")?.Split(',')[0].Trim());
        }
        catch (Exception ex) { s.Gap(ModuleKind.Security, "TPM", $"מצב TPM לא זמין ({ex.GetType().Name})", $"TPM state unavailable ({ex.GetType().Name})"); }
    }

    static void BitLocker(SystemSnapshot s, SecurityData sec)
    {
        if (!s.IsElevated) { s.Gap(ModuleKind.Security, "BitLocker", "מצב BitLocker דורש הרשאות מנהל", "BitLocker state requires administrator rights"); return; }
        try
        {
            foreach (var v in Wmi.Query(@"root\cimv2\Security\MicrosoftVolumeEncryption", "SELECT DriveLetter, ProtectionStatus, ConversionStatus, VolumeType FROM Win32_EncryptableVolume"))
            {
                var letter = v.S("DriveLetter");
                if (letter is null) continue;
                sec.BitLocker.Add(new BitLockerVolume(letter, v.I("ProtectionStatus") switch { 0 => "Off", 1 => "On", _ => "Unknown" },
                    v.I("ConversionStatus") switch { 0 => "FullyDecrypted", 1 => "FullyEncrypted", 2 => "EncryptionInProgress", 3 => "DecryptionInProgress", 4 => "EncryptionPaused", 5 => "DecryptionPaused", _ => null }, null));
            }
        }
        catch (Exception ex) { s.Gap(ModuleKind.Security, "BitLocker", $"מצב BitLocker לא זמין (ייתכן שאינו נתמך במהדורה זו – {ex.GetType().Name})", $"BitLocker state unavailable (may be unsupported on this edition – {ex.GetType().Name})"); }
    }

    static void Accounts(SystemSnapshot s, SecurityData sec)
    {
        try
        {
            var adminNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var group = Wmi.Query("SELECT Name, Domain FROM Win32_Group WHERE LocalAccount=True AND SID='S-1-5-32-544'").FirstOrDefault();
            if (group is not null)
            {
                var gName = group.S("Name")!.Replace("'", "''"); var gDomain = group.S("Domain")!.Replace("'", "''");
                foreach (var gu in Wmi.Query($"SELECT PartComponent FROM Win32_GroupUser WHERE GroupComponent=\"Win32_Group.Domain='{gDomain}',Name='{gName}'\""))
                {
                    var part = gu.S("PartComponent") ?? "";
                    var i = part.LastIndexOf("Name=\"", StringComparison.Ordinal);
                    if (i >= 0) adminNames.Add(part[(i + 6)..].TrimEnd('"'));
                }
            }
            var logons = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var p in Wmi.Query("SELECT Name, LastLogon FROM Win32_NetworkLoginProfile"))
                    if (p.S("Name") is { } n && p.D("LastLogon") is { } d) logons[n.Split('\\').Last()] = d;
            }
            catch { }
            foreach (var u in Wmi.Query("SELECT Name, Disabled, PasswordRequired, SID FROM Win32_UserAccount WHERE LocalAccount=True"))
            {
                var name = u.S("Name") ?? "";
                var sid = u.S("SID") ?? "";
                var rid = sid[(sid.LastIndexOf('-') + 1)..];
                sec.Accounts.Add(new LocalAccount(name, u.B("Disabled") != true, adminNames.Contains(name), u.B("PasswordRequired") ?? true,
                    rid is "500" or "501" or "503" or "504", logons.TryGetValue(name, out var ll) ? ll : null));
            }
        }
        catch (Exception ex) { s.Gap(ModuleKind.Security, "Accounts", $"רשימת חשבונות מקומיים לא זמינה ({ex.GetType().Name})", $"Local account list unavailable ({ex.GetType().Name})"); }
    }

    static Dictionary<int, string> ProcessNames()
    {
        var d = new Dictionary<int, string>();
        foreach (var p in Process.GetProcesses()) { try { d[p.Id] = p.ProcessName; } catch { } finally { p.Dispose(); } }
        return d;
    }

    static void Connections(SystemSnapshot s, SecurityData sec, Dictionary<int, string> names)
    {
        try
        {
            foreach (var c in Wmi.Query(@"root\StandardCimv2", "SELECT LocalAddress, LocalPort, RemoteAddress, RemotePort, State, OwningProcess FROM MSFT_NetTCPConnection"))
            {
                var pid = (int)(c.U("OwningProcess") ?? 0);
                var state = c.I("State") switch { 1 => "Closed", 2 => "Listen", 3 => "SynSent", 4 => "SynReceived", 5 => "Established", 6 => "FinWait1", 7 => "FinWait2", 8 => "CloseWait", 9 => "Closing", 10 => "LastAck", 11 => "TimeWait", 12 => "DeleteTCB", 100 => "Bound", _ => "Unknown" };
                var la = c.S("LocalAddress") ?? ""; var lp = c.I("LocalPort") ?? 0;
                names.TryGetValue(pid, out var pn);
                if (state == "Listen") sec.ListeningPorts.Add(new ListeningPort("TCP", la, lp, pid, pn));
                else if (state is "Established" or "SynSent" or "CloseWait")
                    sec.Connections.Add(new NetConnection("TCP", la, lp, c.S("RemoteAddress") ?? "", c.I("RemotePort") ?? 0, state, pid, pn));
            }
        }
        catch (Exception ex) { s.Gap(ModuleKind.Security, "Connections", $"רשימת חיבורי רשת לא זמינה ({ex.GetType().Name})", $"Network connection list unavailable ({ex.GetType().Name})"); }
    }

    // ---- Browser extensions (read-only parsing of profile files) ----
    static void Extensions(SecurityData sec)
    {
        var local = Env.LocalAppData;
        foreach (var (browser, root) in new[] { ("Chrome", @"Google\Chrome\User Data"), ("Edge", @"Microsoft\Edge\User Data"), ("Brave", @"BraveSoftware\Brave-Browser\User Data"), ("Vivaldi", @"Vivaldi\User Data") })
        {
            var dir = Path.Combine(local, root);
            if (!Directory.Exists(dir)) continue;
            List<string> profiles;
            try { profiles = Directory.EnumerateDirectories(dir).Where(d => Path.GetFileName(d) is "Default" || Path.GetFileName(d).StartsWith("Profile ", StringComparison.Ordinal)).ToList(); } catch { continue; }
            foreach (var profile in profiles) ChromiumProfile(sec, browser, profile);
        }
        var ff = Path.Combine(Env.RoamingAppData, @"Mozilla\Firefox\Profiles");
        if (Directory.Exists(ff))
            foreach (var profile in SafeDirs(ff)) FirefoxProfile(sec, profile);
    }

    static IEnumerable<string> SafeDirs(string d) { try { return Directory.GetDirectories(d); } catch { return Array.Empty<string>(); } }

    static void ChromiumProfile(SecurityData sec, string browser, string profile)
    {
        var disabled = new HashSet<string>();
        foreach (var prefsName in new[] { "Secure Preferences", "Preferences" })
        {
            try
            {
                var prefs = Path.Combine(profile, prefsName);
                if (!File.Exists(prefs)) continue;
                using var doc = JsonDocument.Parse(File.ReadAllBytes(prefs));
                if (doc.RootElement.TryGetProperty("extensions", out var ext) && ext.TryGetProperty("settings", out var settings))
                    foreach (var p in settings.EnumerateObject())
                        if ((p.Value.TryGetProperty("disable_reasons", out var dr) && (dr.ValueKind == JsonValueKind.Number ? dr.GetInt32() != 0 : dr.ValueKind == JsonValueKind.Array && dr.GetArrayLength() > 0))
                            || (p.Value.TryGetProperty("state", out var st) && st.ValueKind == JsonValueKind.Number && st.GetInt32() == 0))
                            disabled.Add(p.Name);
            }
            catch { }
        }
        var extRoot = Path.Combine(profile, "Extensions");
        foreach (var idDir in SafeDirs(extRoot))
        {
            var id = Path.GetFileName(idDir);
            var verDir = SafeDirs(idDir).OrderByDescending(Directory.GetLastWriteTimeUtc).FirstOrDefault();
            if (verDir is null) continue;
            try
            {
                using var m = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(verDir, "manifest.json")));
                var name = m.RootElement.TryGetProperty("name", out var n) ? n.GetString() ?? id : id;
                if (name.StartsWith("__MSG_", StringComparison.Ordinal)) name = ResolveMessage(verDir, name, m.RootElement) ?? id;
                var version = m.RootElement.TryGetProperty("version", out var v) ? v.GetString() : null;
                sec.BrowserExtensions.Add(new BrowserExtension(browser, Path.GetFileName(profile), id, name, version, !disabled.Contains(id)));
            }
            catch { }
        }
    }

    static string? ResolveMessage(string dir, string token, JsonElement manifest)
    {
        var key = token[6..].TrimEnd('_');
        var locales = new List<string>();
        if (manifest.TryGetProperty("default_locale", out var dl) && dl.GetString() is { } def) locales.Add(def);
        locales.AddRange(new[] { "en", "en_US", "he" });
        foreach (var loc in locales.Distinct())
        {
            try
            {
                var f = Path.Combine(dir, "_locales", loc, "messages.json");
                if (!File.Exists(f)) continue;
                using var doc = JsonDocument.Parse(File.ReadAllBytes(f), new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
                foreach (var p in doc.RootElement.EnumerateObject())
                    if (p.Name.Equals(key, StringComparison.OrdinalIgnoreCase) && p.Value.TryGetProperty("message", out var msg)) return msg.GetString();
            }
            catch { }
        }
        return null;
    }

    static void FirefoxProfile(SecurityData sec, string profile)
    {
        try
        {
            var f = Path.Combine(profile, "extensions.json");
            if (!File.Exists(f)) return;
            using var doc = JsonDocument.Parse(File.ReadAllBytes(f));
            if (!doc.RootElement.TryGetProperty("addons", out var addons)) return;
            foreach (var a in addons.EnumerateArray())
            {
                if (a.TryGetProperty("type", out var t) && t.GetString() != "extension") continue;
                if (a.TryGetProperty("location", out var l) && l.GetString() != "app-profile") continue;
                var id = a.TryGetProperty("id", out var i) ? i.GetString() ?? "" : "";
                var name = a.TryGetProperty("defaultLocale", out var loc) && loc.TryGetProperty("name", out var nm) ? nm.GetString() ?? id : id;
                sec.BrowserExtensions.Add(new BrowserExtension("Firefox", Path.GetFileName(profile), id, name, a.TryGetProperty("version", out var v) ? v.GetString() : null,
                    a.TryGetProperty("active", out var act) && act.ValueKind == JsonValueKind.True));
            }
        }
        catch { }
    }

    static void RemoteTools(SystemSnapshot s, SecurityData sec, Dictionary<int, string> names)
    {
        var found = new Dictionary<string, (bool Installed, bool Running, List<string> Evidence)>();
        void Add(string tool, bool installed, bool running, string ev)
        {
            var cur = found.TryGetValue(tool, out var x) ? x : (false, false, new List<string>());
            found[tool] = (cur.Item1 || installed, cur.Item2 || running, cur.Item3.Append(ev).Distinct().ToList());
        }
        foreach (var p in s.Programs ?? new())
            if (SoftwareKnowledge.RemoteToolFromName(p.Name) is { } t) Add(t, true, false, $"Installed: {p.Name}");
        foreach (var n in names.Values.Distinct())
            if (SoftwareKnowledge.RemoteToolFromProcess(n) is { } t) Add(t, false, true, $"Process: {n}");
        foreach (var svc in s.Services ?? new())
            if (SoftwareKnowledge.RemoteToolFromName(svc.DisplayName) is { } t) Add(t, true, svc.State == "Running", $"Service: {svc.DisplayName}");
        foreach (var (tool, v) in found) sec.RemoteTools.Add(new RemoteAccessTool(tool, v.Installed, v.Running, string.Join("; ", v.Evidence)));
    }

    static readonly string[] SystemProcessNames = { "svchost", "lsass", "csrss", "winlogon", "services", "smss", "wininit", "explorer", "spoolsv", "taskhostw", "dwm", "conhost", "rundll32", "dllhost" };

    static void SuspiciousProcesses(SecurityData sec, ScanContext ctx)
    {
        var win = Env.WindowsDir.TrimEnd('\\') + "\\";
        var temp = Path.GetTempPath();
        var risky = new[] { temp, Path.Combine(Env.WindowsDir, "Temp") + "\\", CleanupDefinitions.DownloadsFolder() + "\\", @"\Users\Public\", @"\$Recycle.Bin\", @"\AppData\Local\Temp\" };
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                if (ctx.Token.IsCancellationRequested) break;
                if (p.Id <= 4) continue;
                var path = NativeMethods.GetProcessPath(p.Id);
                if (path is null) continue;
                var name = p.ProcessName;
                var masquerade = SystemProcessNames.Contains(name, StringComparer.OrdinalIgnoreCase) && !path.StartsWith(win, StringComparison.OrdinalIgnoreCase);
                var inRisky = risky.Any(r => path.Contains(r, StringComparison.OrdinalIgnoreCase));
                if (!masquerade && !inRisky) continue;
                var (state, signer) = Authenticode.Check(path);
                if (!masquerade && state == SignatureState.Signed) continue;
                sec.SuspiciousProcesses.Add(new ProcessInfo { Pid = p.Id, Name = name, Path = path, Signature = state, Signer = signer,
                    Description = masquerade ? "System process name outside the Windows folder" : "Unsigned, running from a temporary/download location" });
            }
            catch { }
            finally { p.Dispose(); }
        }
    }

    /// <summary>Tiny adapter so Age() can treat UInt32.MaxValue ("never") as missing.</summary>
    readonly struct ManagementBaseObjectWrapper(System.Management.ManagementBaseObject o)
    {
        public int? Int(string n) => o.P(n) is { } v ? (Convert.ToInt64(v) is var l && l is >= 0 and < int.MaxValue ? (int)l : -1) : null;
    }
}
