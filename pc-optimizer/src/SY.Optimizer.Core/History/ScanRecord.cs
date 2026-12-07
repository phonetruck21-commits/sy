using SY.Optimizer.Core.Diagnostics;
using SY.Optimizer.Core.Models;
using SY.Optimizer.Core.Snapshot;

namespace SY.Optimizer.Core.History;

/// <summary>Key metrics persisted per scan so scans can be compared over time.</summary>
public sealed class ScanMetrics
{
    public int Score { get; set; }
    public int FindingCount { get; set; }
    public int CriticalCount { get; set; }
    public int HighCount { get; set; }
    public double? CpuAverage { get; set; }
    public double? MemoryUsedPercent { get; set; }
    public ulong? SystemFreeBytes { get; set; }
    public int? EnabledStartupItems { get; set; }
    public double? BootSeconds { get; set; }
    public double? BatteryHealth { get; set; }
    public int? DiskWearMax { get; set; }
    public ulong? CleanableBytes { get; set; }
    public double? InternetLatencyMs { get; set; }
    /// <summary>Hardware/OS summary for reports (label key → value). No personal data.</summary>
    public List<SummaryLine> Machine { get; set; } = new();

    public static ScanMetrics From(SystemSnapshot s, DiagnosticResult r) => new()
    {
        Score = r.Score.Overall,
        FindingCount = r.Findings.Count,
        CriticalCount = r.Findings.Count(f => f.Severity == Severity.Critical),
        HighCount = r.Findings.Count(f => f.Severity == Severity.High),
        CpuAverage = s.Performance?.CpuAverage,
        MemoryUsedPercent = s.Performance?.MemoryUsedPercent,
        SystemFreeBytes = s.Storage?.Volumes.FirstOrDefault(v => v.IsSystem)?.FreeBytes,
        EnabledStartupItems = s.StartupItems?.Count(i => i.Enabled && i.Source != StartupSource.Service),
        BootSeconds = s.Boot?.Records.FirstOrDefault()?.BootDuration.TotalSeconds,
        BatteryHealth = s.Hardware?.Battery?.HealthPercent,
        DiskWearMax = s.Storage?.PhysicalDisks.Max(d => d.WearPercent),
        CleanableBytes = s.Storage?.Cleanup.Where(c => c.SafeByDefault).Aggregate(0UL, (a, c) => a + c.SizeBytes),
        InternetLatencyMs = s.Network?.Pings.Where(p => p.Label == "internet" && p.AvgMs is not null).Select(p => p.AvgMs).Min(),
        Machine = MachineSummary.From(s),
    };
}

public sealed class ScanRecord
{
    public long Id { get; set; }
    public DateTimeOffset Timestamp { get; set; }
    public ScanMode Mode { get; set; }
    public string ComputerLabel { get; set; } = "";
    public string? CustomerName { get; set; }
    public ScanMetrics Metrics { get; set; } = new();
    public List<Finding> Findings { get; set; } = new();
    public List<DataGap> Gaps { get; set; } = new();
    public bool Scheduled { get; set; }
}

public sealed record MetricChange(Bi Name, string Before, string After, bool Improved, bool Worsened);

public sealed class ScanComparison
{
    public required ScanRecord Before { get; init; }
    public required ScanRecord After { get; init; }
    public List<Finding> Resolved { get; } = new();
    public List<Finding> New { get; } = new();
    public List<Finding> Persisting { get; } = new();
    public List<MetricChange> Metrics { get; } = new();
    public int ScoreDelta => After.Metrics.Score - Before.Metrics.Score;

    public static ScanComparison Compare(ScanRecord before, ScanRecord after)
    {
        var c = new ScanComparison { Before = before, After = after };
        var b = before.Findings.ToDictionary(f => f.Id);
        var a = after.Findings.ToDictionary(f => f.Id);
        c.Resolved.AddRange(before.Findings.Where(f => !a.ContainsKey(f.Id)));
        c.New.AddRange(after.Findings.Where(f => !b.ContainsKey(f.Id)));
        c.Persisting.AddRange(after.Findings.Where(f => b.ContainsKey(f.Id)));
        var mb = before.Metrics; var ma = after.Metrics;
        Add(c, new("ציון בריאות", "Health score"), mb.Score, ma.Score, higherIsBetter: true, v => v.ToString("0"));
        Add(c, new("ממצאים", "Findings"), mb.FindingCount, ma.FindingCount, false, v => v.ToString("0"));
        Add(c, new("מקום פנוי בכונן המערכת", "System drive free space"), mb.SystemFreeBytes, ma.SystemFreeBytes, true, v => Fmt.Bytes((ulong)v));
        Add(c, new("פריטי הפעלה פעילים", "Enabled startup items"), mb.EnabledStartupItems, ma.EnabledStartupItems, false, v => v.ToString("0"));
        Add(c, new("זמן אתחול (שניות)", "Boot time (s)"), mb.BootSeconds, ma.BootSeconds, false, v => v.ToString("0.0"));
        Add(c, new("עומס מעבד ממוצע", "Average CPU"), mb.CpuAverage, ma.CpuAverage, false, v => Fmt.Pct(v));
        Add(c, new("שימוש בזיכרון", "Memory used"), mb.MemoryUsedPercent, ma.MemoryUsedPercent, false, v => Fmt.Pct(v));
        Add(c, new("נפח שניתן לנקות", "Cleanable space"), mb.CleanableBytes, ma.CleanableBytes, false, v => Fmt.Bytes((ulong)v));
        Add(c, new("השהיית אינטרנט (ms)", "Internet latency (ms)"), mb.InternetLatencyMs, ma.InternetLatencyMs, false, v => v.ToString("0"));
        Add(c, new("בריאות סוללה", "Battery health"), mb.BatteryHealth, ma.BatteryHealth, true, v => Fmt.Pct(v));
        Add(c, new("שחיקת SSD מרבית", "Max SSD wear"), mb.DiskWearMax, ma.DiskWearMax, false, v => Fmt.Pct(v));
        return c;
    }

    static void Add(ScanComparison c, Bi name, double? before, double? after, bool higherIsBetter, Func<double, string> fmt)
    {
        if (before is null && after is null) return;
        var bv = before; var av = after;
        var improved = bv is not null && av is not null && (higherIsBetter ? av > bv : av < bv);
        var worsened = bv is not null && av is not null && (higherIsBetter ? av < bv : av > bv);
        c.Metrics.Add(new MetricChange(name, bv is null ? "—" : fmt(bv.Value), av is null ? "—" : fmt(av.Value), improved, worsened));
    }
}

/// <summary>Detects degradation between consecutive scans for the alert center.</summary>
public static class DegradationDetector
{
    public sealed record Alert(Severity Severity, Bi Message);

    public static List<Alert> Detect(ScanRecord previous, ScanRecord current)
    {
        var alerts = new List<Alert>();
        var p = previous.Metrics; var c = current.Metrics;
        if (c.Score <= p.Score - 10) alerts.Add(new(Severity.Medium, new($"ציון הבריאות ירד מ-{p.Score} ל-{c.Score}.", $"Health score dropped from {p.Score} to {c.Score}.")));
        if (c.CriticalCount > p.CriticalCount) alerts.Add(new(Severity.High, new($"נוספו ממצאים קריטיים ({c.CriticalCount}).", $"New critical findings ({c.CriticalCount}).")));
        if (p.SystemFreeBytes is { } pf && c.SystemFreeBytes is { } cf && pf > cf && pf - cf > 10UL * 1024 * 1024 * 1024)
            alerts.Add(new(Severity.Low, new($"המקום הפנוי בכונן המערכת ירד ב-{Fmt.Bytes(pf - cf)}.", $"System drive free space dropped by {Fmt.Bytes(pf - cf)}.")));
        if (p.BatteryHealth is { } pb && c.BatteryHealth is { } cb && pb - cb >= 5)
            alerts.Add(new(Severity.Medium, new($"בריאות הסוללה ירדה מ-{Fmt.Pct(pb)} ל-{Fmt.Pct(cb)}.", $"Battery health dropped from {Fmt.Pct(pb)} to {Fmt.Pct(cb)}.")));
        if (p.DiskWearMax is { } pw && c.DiskWearMax is { } cw && cw - pw >= 5)
            alerts.Add(new(Severity.Medium, new($"שחיקת ה-SSD עלתה מ-{pw}% ל-{cw}%.", $"SSD wear rose from {pw}% to {cw}%.")));
        if (p.BootSeconds is { } pbs && c.BootSeconds is { } cbs && cbs > pbs * 1.3 && cbs - pbs > 10)
            alerts.Add(new(Severity.Low, new($"זמן האתחול התארך מ-{pbs:0} ל-{cbs:0} שניות.", $"Boot time increased from {pbs:0} to {cbs:0} seconds.")));
        var newFailures = current.Findings.Where(f => f.RuleId is "hw.disk.failing" or "hw.disk.warning" or "ai.diskFailing" && !previous.Findings.Any(x => x.Id == f.Id)).ToList();
        foreach (var f in newFailures) alerts.Add(new(Severity.Critical, f.Title));
        return alerts;
    }
}
