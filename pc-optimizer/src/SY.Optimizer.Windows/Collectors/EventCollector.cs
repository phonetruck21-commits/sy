using System.Diagnostics.Eventing.Reader;
using System.ServiceProcess;
using System.Xml.Linq;
using SY.Optimizer.Core.Models;
using SY.Optimizer.Core.Snapshot;

namespace SY.Optimizer.Windows.Collectors;

internal static class EventCollector
{
    static readonly (string Name, string Display)[] Essential =
    {
        ("Winmgmt", "Windows Management Instrumentation"), ("EventLog", "Windows Event Log"), ("Dhcp", "DHCP Client"), ("Dnscache", "DNS Client"),
        ("Audiosrv", "Windows Audio"), ("RpcSs", "Remote Procedure Call (RPC)"), ("Schedule", "Task Scheduler"), ("LanmanWorkstation", "Workstation"),
        ("Spooler", "Print Spooler"), ("WSearch", "Windows Search"), ("BFE", "Base Filtering Engine"), ("mpssvc", "Windows Defender Firewall"), ("CryptSvc", "Cryptographic Services"),
    };

    public static void CollectBoot(SystemSnapshot s, ScanContext ctx)
    {
        var boot = new BootInfo { Source = "Microsoft-Windows-Diagnostics-Performance/Operational (Event 100)" };
        try
        {
            var q = new EventLogQuery("Microsoft-Windows-Diagnostics-Performance/Operational", PathType.LogName, "*[System[(EventID=100)]]") { ReverseDirection = true };
            using var reader = new EventLogReader(q);
            for (var i = 0; i < 10; i++)
            {
                using var rec = reader.ReadEvent();
                if (rec is null) break;
                var data = Data(rec);
                if (data.TryGetValue("BootTime", out var bt) && long.TryParse(bt, out var ms) && ms > 0)
                    boot.Records.Add(new BootRecord(rec.TimeCreated ?? DateTime.Now, TimeSpan.FromMilliseconds(ms),
                        data.TryGetValue("MainPathBootTime", out var mp) && long.TryParse(mp, out var mpv) ? TimeSpan.FromMilliseconds(mpv) : null,
                        data.TryGetValue("BootPostBootTime", out var pb) && long.TryParse(pb, out var pbv) ? TimeSpan.FromMilliseconds(pbv) : null));
            }
            s.Boot = boot;
            if (boot.Records.Count == 0) s.Gap(ModuleKind.Startup, "Boot time", "Windows לא רשם מדידות זמן אתחול (ייתכן שהאבחון כבוי)", "Windows has not recorded boot timings (diagnostics may be off)");
        }
        catch (UnauthorizedAccessException) { s.Gap(ModuleKind.Startup, "Boot time", "מדידת זמן אתחול דורשת הרשאות מנהל", "Boot time measurement requires administrator rights"); }
        catch (Exception ex) { s.Gap(ModuleKind.Startup, "Boot time", $"זמן אתחול לא זמין ({ex.GetType().Name})", $"Boot time unavailable ({ex.GetType().Name})"); }
    }

    public static void Collect(SystemSnapshot s, ScanContext ctx)
    {
        var days = ctx.Mode == ScanMode.Quick ? 7 : 30;
        var e = new EventData { DaysCovered = days };
        s.Events = e;
        var since = DateTime.UtcNow.AddDays(-days).ToString("o");
        var window = $"TimeCreated[@SystemTime>='{since}']";

        // BugChecks (WER 1001 with BugCheck source in System log)
        Read(s, "System", $"*[System[Provider[@Name='Microsoft-Windows-WER-SystemErrorReporting' or @Name='BugCheck'] and (EventID=1001) and {window}]]", 50, rec =>
        {
            var props = rec.Properties.Select(p => p.Value?.ToString() ?? "").ToList();
            var code = props.FirstOrDefault(p => p.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) ?? props.FirstOrDefault() ?? "?";
            var dump = props.FirstOrDefault(p => p.EndsWith(".dmp", StringComparison.OrdinalIgnoreCase));
            e.BugChecks.Add(new BugCheckEvent(rec.TimeCreated ?? DateTime.Now, NormalizeCode(code), props.Count > 1 ? props[1] : null, dump));
        });
        Read(s, "System", $"*[System[Provider[@Name='Microsoft-Windows-Kernel-Power'] and (EventID=41) and {window}]]", 200, _ => e.UnexpectedShutdowns++);
        Read(s, "System", $"*[System[Provider[@Name='Microsoft-Windows-WHEA-Logger'] and (Level=1 or Level=2 or Level=3) and {window}]]", 500, _ => e.WheaErrors++);
        Read(s, "System", $"*[System[Provider[@Name='disk' or @Name='Disk'] and (EventID=7 or EventID=51 or EventID=153) and {window}]]", 500, _ => e.DiskErrors++);
        Read(s, "System", $"*[System[Provider[@Name='Ntfs' or @Name='Microsoft-Windows-Ntfs'] and (EventID=55 or EventID=98) and (Level=1 or Level=2) and {window}]]", 500, _ => e.DiskErrors++);
        Read(s, "Application", $"*[System[Provider[@Name='Application Error'] and (EventID=1000) and {window}]]", 300, rec =>
        {
            var p = rec.Properties.Select(x => x.Value?.ToString()).ToList();
            e.Crashes.Add(new CrashEvent(rec.TimeCreated ?? DateTime.Now, p.ElementAtOrDefault(0) ?? "?", p.ElementAtOrDefault(3), p.ElementAtOrDefault(6)));
        });

        if (ctx.Deep)
        {
            var summary = new Dictionary<(string, string, int, string), (int Count, DateTime Last, string? Msg)>();
            foreach (var log in new[] { "System", "Application" })
                Read(s, log, $"*[System[(Level=1 or Level=2) and {window}]]", 2000, rec =>
                {
                    var key = (log, rec.ProviderName ?? "?", rec.Id, rec.Level == 1 ? "Critical" : "Error");
                    var cur = summary.GetValueOrDefault(key);
                    string? msg = cur.Msg;
                    if (msg is null) { try { msg = rec.FormatDescription(); } catch { } }
                    summary[key] = (cur.Count + 1, cur.Last > (rec.TimeCreated ?? DateTime.MinValue) ? cur.Last : rec.TimeCreated ?? DateTime.Now, msg is { Length: > 300 } ? msg[..300] : msg);
                });
            e.CriticalAndErrors = summary.Select(kv => new EventSummary(kv.Key.Item1, kv.Key.Item2, kv.Key.Item3, kv.Key.Item4, kv.Value.Count, kv.Value.Last, kv.Value.Msg))
                .OrderByDescending(x => x.Count).Take(100).ToList();
        }

        try
        {
            var dumpDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Minidump");
            if (Directory.Exists(dumpDir)) e.Minidumps = Directory.EnumerateFiles(dumpDir, "*.dmp").OrderByDescending(File.GetLastWriteTime).Take(20).ToList();
        }
        catch (UnauthorizedAccessException) { }

        foreach (var (name, display) in Essential)
        {
            try
            {
                using var sc = new ServiceController(name);
                var start = sc.StartType;
                if (start != ServiceStartMode.Automatic) continue; // only auto-start services are expected to run
                var state = sc.Status.ToString();
                e.CriticalServices.Add(new ServiceCheck(name, display, "Running", state, start.ToString()));
            }
            catch (InvalidOperationException) { } // service not installed
        }
    }

    static void Read(SystemSnapshot s, string log, string xpath, int max, Action<EventRecord> handle)
    {
        try
        {
            using var reader = new EventLogReader(new EventLogQuery(log, PathType.LogName, xpath) { ReverseDirection = true });
            for (var i = 0; i < max; i++)
            {
                using var rec = reader.ReadEvent();
                if (rec is null) break;
                handle(rec);
            }
        }
        catch (EventLogNotFoundException) { }
        catch (UnauthorizedAccessException) { s.Gap(ModuleKind.Repair, $"Event log {log}", $"אין הרשאה לקרוא את יומן {log}", $"No permission to read the {log} log"); }
        catch (EventLogException ex) { s.Gap(ModuleKind.Repair, $"Event log {log}", $"שגיאה בקריאת יומן {log}: {ex.Message}", $"Error reading {log} log: {ex.Message}"); }
    }

    static Dictionary<string, string> Data(EventRecord rec)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var x = XDocument.Parse(rec.ToXml());
            XNamespace ns = "http://schemas.microsoft.com/win/2004/08/events/event";
            foreach (var el in x.Descendants(ns + "Data"))
                if (el.Attribute("Name")?.Value is { } n) d[n] = el.Value;
        }
        catch { }
        return d;
    }

    static string NormalizeCode(string code)
    {
        var token = code.Split(new[] { ' ', '(', ',' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? code;
        return Core.Knowledge.BugCheckCodes.TryParse(token, out var v) ? $"0x{v:X8}" : token;
    }
}
