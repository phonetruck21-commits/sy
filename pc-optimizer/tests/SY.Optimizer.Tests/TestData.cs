using SY.Optimizer.Core.History;
using SY.Optimizer.Core.Models;

namespace SY.Optimizer.Tests;

static class TestData
{
    public static Finding Finding(string id, Severity sev, Confidence conf = Confidence.High, ModuleKind module = ModuleKind.Storage, FixProposal? fix = null, string? rule = null) => new()
    {
        Id = id, RuleId = rule ?? id.Split('|')[0], Module = module,
        Title = new Bi("כותרת " + id, "Title " + id), Explanation = new Bi("הסבר", "Explanation"), Source = "test",
        Severity = sev, Confidence = conf, Recommendation = new Bi("המלצה", "Recommendation"), Risk = new Bi("סיכון", "Risk"), Impact = new Bi("השפעה", "Impact"), Fix = fix,
    };

    public static ScanRecord Record(int score, params Finding[] findings) => new()
    {
        Timestamp = DateTimeOffset.Now, Mode = ScanMode.Quick, ComputerLabel = "PC-TEST",
        Metrics = new ScanMetrics { Score = score, FindingCount = findings.Length, CriticalCount = findings.Count(f => f.Severity == Severity.Critical), HighCount = findings.Count(f => f.Severity == Severity.High) },
        Findings = findings.ToList(),
    };
}
