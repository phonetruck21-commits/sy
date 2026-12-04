using SY.Optimizer.Core.Branding;
using SY.Optimizer.Core.Diagnostics;
using SY.Optimizer.Core.Execution;
using SY.Optimizer.Core.History;
using SY.Optimizer.Core.Models;

namespace SY.Optimizer.Reports;

/// <summary>Everything a technician report contains. Built from stored history so reports can be produced later.</summary>
public sealed class ReportModel
{
    public Lang Lang { get; init; } = Lang.He;
    public required ScanRecord Scan { get; init; }
    public ScanComparison? Comparison { get; init; }
    public IReadOnlyList<JournalEntry> Actions { get; init; } = Array.Empty<JournalEntry>();
    public string? TechnicianName { get; init; }
    public string? CustomerName { get; init; }
    public string? CustomerPhone { get; init; }
    public string? TicketNumber { get; init; }
    public string? Notes { get; init; }
    public byte[]? LogoPng { get; init; }
    public DateTimeOffset GeneratedAt { get; init; } = DateTimeOffset.Now;

    public string T(Bi b) => b.Get(Lang);
    public string T(string he, string en) => Lang == Lang.He ? he : en;

    public IEnumerable<Finding> Findings => Scan.Findings;
    public IEnumerable<Finding> UpgradeRecommendations => Scan.Findings.Where(f => f.RuleId.StartsWith("upgrade.", StringComparison.Ordinal));
    public IEnumerable<Finding> FollowUp => (Comparison?.After.Findings ?? Scan.Findings)
        .Where(f => f.Severity >= Severity.Medium && !f.RuleId.StartsWith("upgrade.", StringComparison.Ordinal))
        .Where(f => !Actions.Any(a => a.FindingId == f.Id && a.Status == ActionStatus.Succeeded));
    public ulong BytesFreed => Actions.Where(a => a.Status == ActionStatus.Succeeded).Aggregate(0UL, (s, a) => s + a.BytesFreed);
    public Bi Grade => HealthScore.GradeOf(Scan.Metrics.Score);

    public static string BrandLine(Lang l) => $"{Brand.Owner} – {(l == Lang.He ? Brand.TaglineHe : Brand.TaglineEn)} · {Brand.Website} · {Brand.Phone}";
}
