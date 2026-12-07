using System.Diagnostics;
using SY.Optimizer.Core.Diagnostics;
using SY.Optimizer.Core.Models;
using SY.Optimizer.Core.Snapshot;
using SY.Optimizer.Windows.Collectors;
using SY.Optimizer.Windows.Infrastructure;

namespace SY.Optimizer.Windows;

public sealed record ScanOptions(ScanMode Mode, int SampleSeconds = 8, string? LargeScanRoot = null, bool IncludeDuplicates = true);

public sealed record ScanOutcome(SystemSnapshot Snapshot, DiagnosticResult Result, bool Cancelled)
{
    public Core.History.ScanRecord ToRecord(bool scheduled = false, string? customer = null) => new()
    {
        Timestamp = Snapshot.CollectedAt, Mode = Snapshot.Mode, ComputerLabel = Snapshot.Machine.ComputerName ?? Environment.MachineName, CustomerName = customer,
        Metrics = Core.History.ScanMetrics.From(Snapshot, Result), Findings = Result.Findings, Gaps = Result.Gaps, Scheduled = scheduled,
    };
}

/// <summary>
/// Runs every collector (read-only), isolating failures: a collector that throws becomes a documented data gap, never a crash
/// and never invented data. Then runs the rule engine.
/// </summary>
public sealed class ScanService
{
    readonly DiagnosticEngine _engine = new();

    public async Task<ScanOutcome> ScanAsync(ScanOptions options, IProgress<ScanProgress>? progress, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        var elevated = Env.IsElevated;
        var s = new SystemSnapshot { Mode = options.Mode, IsElevated = elevated, CollectedAt = DateTimeOffset.Now };
        var ctx = new ScanContext
        {
            Mode = options.Mode, Token = ct, Progress = progress, IsElevated = elevated,
            SampleSeconds = Math.Clamp(options.Mode == ScanMode.Quick ? Math.Min(options.SampleSeconds, 5) : options.SampleSeconds, 3, 30),
            LargeScanRoot = options.LargeScanRoot, IncludeDuplicates = options.IncludeDuplicates && options.Mode != ScanMode.Quick,
        };
        if (!elevated) s.Gap(ModuleKind.System, "Elevation", "הסריקה רצה ללא הרשאות מנהל – חלק מהנתונים (SMART, TPM, BitLocker, נקודות שחזור) לא נאספו", "The scan ran without administrator rights – some data (SMART, TPM, BitLocker, restore points) was not collected");

        var cancelled = false;
        try
        {
            Report(progress, 2, "מזהה את המחשב…", "Identifying the computer…");
            await Run(s, ModuleKind.System, () => { MachineCollector.Collect(s, ctx); return Task.CompletedTask; });

            // Performance sampling takes several seconds – run it alongside the registry/event collectors.
            var perf = Run(s, ModuleKind.Performance, () => PerformanceCollector.CollectAsync(s, ctx));
            Report(progress, 8, "בודק שירותים ותוכניות הפעלה…", "Checking services and startup items…");
            await Run(s, ModuleKind.Startup, () => { ServiceCollector.Collect(s, ctx); return Task.CompletedTask; });
            await Run(s, ModuleKind.Startup, () => StartupCollector.CollectAsync(s, ctx));
            Report(progress, 16, "קורא יומני אירועים…", "Reading event logs…");
            await Run(s, ModuleKind.Repair, () => { EventCollector.CollectBoot(s, ctx); EventCollector.Collect(s, ctx); return Task.CompletedTask; });
            Report(progress, 24, "מאתר תוכנות מותקנות…", "Listing installed software…");
            await Run(s, ModuleKind.Software, () => SoftwareCollector.CollectAsync(s, ctx));
            Report(progress, 32, "מודד ביצועים…", "Measuring performance…");
            await perf;

            Report(progress, 38, "בודק אחסון…", "Checking storage…");
            await Run(s, ModuleKind.Storage, () => StorageCollector.CollectAsync(s, ctx));
            Report(progress, 66, "בודק אבטחה…", "Checking security…");
            await Run(s, ModuleKind.Security, () => SecurityCollector.CollectAsync(s, ctx));
            Report(progress, 78, "בודק גיבויים…", "Checking backups…");
            await Run(s, ModuleKind.Backup, () => { BackupCollector.Collect(s); return Task.CompletedTask; });
            Report(progress, 83, "בודק חומרה…", "Checking hardware…");
            await Run(s, ModuleKind.Hardware, () => HardwareCollector.CollectAsync(s, ctx));
            Report(progress, 90, "בודק רשת…", "Checking network…");
            await Run(s, ModuleKind.Network, () => NetworkCollector.CollectAsync(s, ctx));
        }
        catch (OperationCanceledException) { cancelled = true; s.Gap(ModuleKind.System, "Cancelled", "הסריקה בוטלה ע\"י המשתמש – התוצאות חלקיות", "The scan was cancelled by the user – results are partial"); }

        Report(progress, 97, "מנתח ממצאים…", "Analysing findings…");
        s.Duration = sw.Elapsed;
        var result = _engine.Analyze(s, DateTimeOffset.Now);
        Report(progress, 100, cancelled ? "הסריקה בוטלה" : "הסריקה הושלמה", cancelled ? "Scan cancelled" : "Scan complete");
        return new ScanOutcome(s, result, cancelled);
    }

    static void Report(IProgress<ScanProgress>? p, int pct, string he, string en) => p?.Report(new ScanProgress(pct, new Bi(he, en)));

    static async Task Run(SystemSnapshot s, ModuleKind module, Func<Task> collector)
    {
        try { await collector(); }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            Log.Error($"Collector {module} failed", ex);
            s.Gap(module, $"Collector:{module}", $"חלק מהנתונים במודול זה לא נאספו עקב שגיאה ({ex.GetType().Name}: {ex.Message})", $"Some data in this module was not collected due to an error ({ex.GetType().Name}: {ex.Message})");
        }
    }
}
