using SY.Optimizer.Core.Models;

namespace SY.Optimizer.Core.Diagnostics;

/// <summary>
/// Documented health score (0–100). Starts at 100 and deducts per finding:
///   deduction = SeverityWeight × ConfidenceFactor
///   SeverityWeight: Critical 25, High 12, Medium 6, Low 2, Info 0
///   ConfidenceFactor: High 1.0, Medium 0.7, Low 0.4
/// Deductions are capped at 35 points per module so a single area cannot zero the score alone.
/// Module sub-scores use the same formula with a 100-point budget per module.
/// </summary>
public static class HealthScore
{
    public const int ModuleCap = 35;

    public static double Weight(Severity s) => s switch { Severity.Critical => 25, Severity.High => 12, Severity.Medium => 6, Severity.Low => 2, _ => 0 };
    public static double Factor(Confidence c) => c switch { Confidence.High => 1.0, Confidence.Medium => 0.7, _ => 0.4 };
    public static double Deduction(Finding f) => Weight(f.Severity) * Factor(f.Confidence);

    public sealed record Result(int Overall, IReadOnlyDictionary<ModuleKind, int> Modules, Bi Grade);

    public static Result Compute(IEnumerable<Finding> findings)
    {
        var list = findings.ToList();
        var byModule = list.GroupBy(f => f.Module).ToDictionary(g => g.Key, g => g.Sum(Deduction));
        var total = byModule.Values.Sum(v => Math.Min(ModuleCap, v));
        var overall = (int)Math.Round(Math.Clamp(100 - total, 0, 100));
        var modules = Enum.GetValues<ModuleKind>().ToDictionary(m => m, m => (int)Math.Round(Math.Clamp(100 - byModule.GetValueOrDefault(m) * 2, 0, 100)));
        // Any critical finding caps the score at 59 so the dashboard never shows "good" while a critical issue exists.
        if (list.Any(f => f.Severity == Severity.Critical && f.Confidence != Confidence.Low)) overall = Math.Min(overall, 59);
        return new Result(overall, modules, GradeOf(overall));
    }

    public static Bi GradeOf(int score) => score switch
    {
        >= 90 => new("מצוין", "Excellent"),
        >= 75 => new("טוב", "Good"),
        >= 60 => new("סביר – מומלץ טיפול", "Fair – attention recommended"),
        >= 40 => new("דורש טיפול", "Needs attention"),
        _ => new("מצב קריטי", "Critical"),
    };
}
