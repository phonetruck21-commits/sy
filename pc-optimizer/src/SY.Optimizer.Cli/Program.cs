using System.Text;
using SY.Optimizer.Core.Branding;
using SY.Optimizer.Core.History;
using SY.Optimizer.Core.Models;
using SY.Optimizer.Data;
using SY.Optimizer.Reports;
using SY.Optimizer.Windows;
using SY.Optimizer.Windows.Execution;
using SY.Optimizer.Windows.Infrastructure;

namespace SY.Optimizer.Cli;

/// <summary>
/// Command-line front end. Scans and reports only – it never applies fixes (fixes require interactive approval in the app).
/// Used by scheduled scans and by CI smoke tests on real Windows runners.
/// </summary>
public static class Program
{
    const string Usage = """
        S.Y PC OPTIMIZER AI – command line
          SYOptimizerCli scan [--mode quick|deep|pro] [--scheduled] [--no-save] [--out <dir>] [--format html,pdf,json,csv] [--lang he|en] [--data <dir>]
          SYOptimizerCli history [--data <dir>]
          SYOptimizerCli report <scanId> --out <dir> [--format html,pdf,json,csv] [--lang he|en] [--data <dir>]
          SYOptimizerCli actions
        Exit codes: 0 = OK, 1 = scan completed with critical findings, 2 = usage error, 3 = runtime error, 4 = cancelled.
        """;

    public static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (args.Length > 0 && args[0] == "--elevated-worker") return await ElevatedWorker.RunAsync(args);
        if (args.Length == 0 || args[0] is "-h" or "--help" or "/?") { Console.WriteLine(Usage); return args.Length == 0 ? 2 : 0; }

        var opts = ParseOptions(args.Skip(1).ToArray(), out var positional);
        if (opts.TryGetValue("data", out var dataDir)) AppPaths.Override(dataDir);
        Log.Directory = AppPaths.LogsDirectory;
        var lang = opts.GetValueOrDefault("lang") == "en" ? Lang.En : Lang.He;
        try
        {
            return args[0] switch
            {
                "scan" => await Scan(opts, lang),
                "history" => History(),
                "report" when positional.Count == 1 && long.TryParse(positional[0], out var id) => Report(id, opts, lang),
                "actions" => Actions(),
                _ => Fail(Usage),
            };
        }
        catch (Exception ex)
        {
            Log.Error("CLI failed", ex);
            Console.Error.WriteLine($"Error: {ex.GetType().Name}: {ex.Message}");
            return 3;
        }
    }

    static int Fail(string msg) { Console.Error.WriteLine(msg); return 2; }

    static Dictionary<string, string> ParseOptions(string[] args, out List<string> positional)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        positional = new();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i].StartsWith("--", StringComparison.Ordinal))
            {
                var key = args[i][2..];
                if (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal)) d[key] = args[++i]; else d[key] = "true";
            }
            else positional.Add(args[i]);
        }
        return d;
    }

    static async Task<int> Scan(Dictionary<string, string> opts, Lang lang)
    {
        var mode = (opts.GetValueOrDefault("mode") ?? "quick").ToLowerInvariant() switch { "deep" => ScanMode.Deep, "pro" => ScanMode.Pro, "quick" => ScanMode.Quick, _ => (ScanMode?)null };
        if (mode is null) return Fail("Invalid --mode");
        var scheduled = opts.ContainsKey("scheduled");
        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

        Console.WriteLine($"{Brand.ProductName} {Brand.Version} – {(lang == Lang.He ? "סריקה" : "scan")} ({mode}){(Env.IsElevated ? " [admin]" : "")}");
        var lastPct = -1;
        var progress = new Progress<Windows.Collectors.ScanProgress>(p => { if (p.Percent != lastPct) { lastPct = p.Percent; Console.WriteLine($"  [{p.Percent,3}%] {p.Step.Get(lang)}"); } });
        var service = new ScanService();
        Database? db = null; HistoryStore? store = null; AppSettings? settings = null;
        if (!opts.ContainsKey("no-save")) { db = new Database(AppPaths.DatabasePath); store = new HistoryStore(db); settings = new SettingsStore(db).Load(); }

        var outcome = await service.ScanAsync(new ScanOptions(mode.Value, settings?.SampleSeconds ?? 8, settings?.LargeScanRoot, settings?.IncludeDuplicateScanInDeep ?? true), progress, cts.Token);
        var record = outcome.ToRecord(scheduled, settings?.CustomerName);
        ScanRecord? previous = null;
        if (store is not null)
        {
            previous = store.LatestScan(record.ComputerLabel);
            record.Id = store.SaveScan(record);
            if (previous is not null)
                foreach (var alert in DegradationDetector.Detect(previous, record)) store.AddNotification(alert.Severity, alert.Message);
            if (scheduled) store.AddNotification(Severity.Info, new Bi($"סריקה מתוזמנת הושלמה – ציון {record.Metrics.Score}", $"Scheduled scan finished – score {record.Metrics.Score}"));
        }

        Console.WriteLine();
        Console.WriteLine($"{(lang == Lang.He ? "ציון בריאות" : "Health score")}: {record.Metrics.Score}/100 – {Core.Diagnostics.HealthScore.GradeOf(record.Metrics.Score).Get(lang)}");
        foreach (var g in record.Findings.GroupBy(f => f.Severity).OrderByDescending(g => g.Key)) Console.WriteLine($"  {Labels.Of(g.Key).Get(lang)}: {g.Count()}");
        foreach (var f in record.Findings.Where(f => f.Severity >= Severity.Medium).Take(15)) Console.WriteLine($"  • [{Labels.Of(f.Severity).Get(lang)}] {f.Title.Get(lang)}");
        Console.WriteLine($"{(lang == Lang.He ? "נתונים שלא נאספו" : "Data not collected")}: {record.Gaps.Count}");
        if (outcome.Result.RuleErrors.Count > 0) Console.WriteLine($"Rule errors: {string.Join("; ", outcome.Result.RuleErrors)}");

        if (opts.TryGetValue("out", out var outDir))
            WriteReports(new ReportModel { Lang = lang, Scan = record, Comparison = previous is null ? null : ScanComparison.Compare(previous, record), TechnicianName = settings?.TechnicianName,
                CustomerName = settings?.CustomerName, CustomerPhone = settings?.CustomerPhone, TicketNumber = settings?.TicketNumber, LogoPng = Logo() }, outDir, opts.GetValueOrDefault("format") ?? "html,json");

        if (outcome.Cancelled) return 4;
        return record.Findings.Any(f => f.Severity == Severity.Critical) ? 1 : 0;
    }

    static int History()
    {
        var store = new HistoryStore(new Database(AppPaths.DatabasePath));
        foreach (var s in store.ListScans()) Console.WriteLine($"{s.Id,5}  {s.Timestamp:yyyy-MM-dd HH:mm}  {s.Mode,-5}  {s.Metrics.Score,3}  {s.ComputerLabel}{(s.Scheduled ? "  (scheduled)" : "")}");
        return 0;
    }

    static int Report(long id, Dictionary<string, string> opts, Lang lang)
    {
        if (!opts.TryGetValue("out", out var outDir)) return Fail("--out is required");
        var db = new Database(AppPaths.DatabasePath);
        var store = new HistoryStore(db);
        var scan = store.GetScan(id);
        if (scan is null) return Fail($"Scan {id} not found");
        var settings = new SettingsStore(db).Load();
        var prev = store.LatestScan(scan.ComputerLabel, id);
        var journal = store.ListAsync().GetAwaiter().GetResult().Where(j => j.Timestamp >= scan.Timestamp).ToList();
        WriteReports(new ReportModel { Lang = lang, Scan = scan, Comparison = prev is null ? null : ScanComparison.Compare(prev, scan), Actions = journal, TechnicianName = settings.TechnicianName,
            CustomerName = settings.CustomerName, CustomerPhone = settings.CustomerPhone, TicketNumber = settings.TicketNumber, LogoPng = Logo() }, outDir, opts.GetValueOrDefault("format") ?? "html,pdf");
        return 0;
    }

    static void WriteReports(ReportModel m, string outDir, string formats)
    {
        Directory.CreateDirectory(outDir);
        var stem = Path.Combine(outDir, $"SY-Report-{m.Scan.ComputerLabel}-{m.Scan.Timestamp:yyyyMMdd-HHmm}");
        foreach (var f in formats.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            switch (f.ToLowerInvariant())
            {
                case "html": File.WriteAllText(stem + ".html", HtmlReportWriter.Render(m), new UTF8Encoding(false)); break;
                case "pdf": File.WriteAllBytes(stem + ".pdf", PdfReportWriter.Render(m)); break;
                case "json": File.WriteAllText(stem + ".json", DataExport.ToJson(m), new UTF8Encoding(false)); break;
                case "csv": File.WriteAllBytes(stem + "-findings.csv", DataExport.FindingsCsv(m)); File.WriteAllBytes(stem + "-actions.csv", DataExport.ActionsCsv(m)); break;
                default: Console.Error.WriteLine($"Unknown format '{f}' skipped."); continue;
            }
            Console.WriteLine($"  → {stem}.{f}");
        }
    }

    static byte[]? Logo()
    {
        using var s = typeof(Program).Assembly.GetManifestResourceStream("SY.Optimizer.Cli.logo.png");
        if (s is null) return null;
        using var ms = new MemoryStream(); s.CopyTo(ms); return ms.ToArray();
    }

    static int Actions()
    {
        foreach (var a in Core.Actions.ActionCatalog.All)
            Console.WriteLine($"{a.Id,-28} admin={(a.RequiresAdmin ? "yes" : "no "),-3} {a.Reversibility,-20} reboot={a.Reboot,-5} {a.CommandDisplay}");
        return 0;
    }
}
