using SY.Optimizer.Core.Diagnostics;
using SY.Optimizer.Core.Models;
using static SY.Optimizer.Tests.TestData;

namespace SY.Optimizer.Tests;

public class HealthScoreTests
{
    [Fact]
    public void NoFindings_Is100_Excellent()
    {
        var r = HealthScore.Compute(Array.Empty<Finding>());
        Assert.Equal(100, r.Overall);
        Assert.Equal("Excellent", r.Grade.En);
    }

    [Theory]
    [InlineData(Severity.High, Confidence.High, 88)]   // 100 - 12*1.0
    [InlineData(Severity.Medium, Confidence.Medium, 96)] // 100 - 6*0.7 = 95.8
    [InlineData(Severity.Low, Confidence.Low, 99)]     // 100 - 2*0.4 = 99.2
    [InlineData(Severity.Info, Confidence.High, 100)]
    public void Deduction_FollowsDocumentedFormula(Severity s, Confidence c, int expected)
        => Assert.Equal(expected, HealthScore.Compute(new[] { Finding("x", s, c) }).Overall);

    [Fact]
    public void ModuleDeductions_AreCappedAt35()
    {
        var many = Enumerable.Range(0, 10).Select(i => Finding("h" + i, Severity.High, module: ModuleKind.Storage)).ToArray(); // 120 points
        Assert.Equal(65, HealthScore.Compute(many).Overall);
    }

    [Fact]
    public void CriticalFinding_CapsScoreAt59()
    {
        var r = HealthScore.Compute(new[] { Finding("c", Severity.Critical, Confidence.High) }); // 100-25 = 75 → capped
        Assert.Equal(59, r.Overall);
    }

    [Fact]
    public void LowConfidenceCritical_DoesNotCap()
        => Assert.Equal(90, HealthScore.Compute(new[] { Finding("c", Severity.Critical, Confidence.Low) }).Overall); // 100 - 10

    [Fact]
    public void ScoreNeverNegative()
    {
        var all = Enum.GetValues<ModuleKind>().SelectMany(m => Enumerable.Range(0, 5).Select(i => Finding($"{m}{i}", Severity.Critical, module: m))).ToArray();
        var r = HealthScore.Compute(all);
        Assert.InRange(r.Overall, 0, 100);
        Assert.All(r.Modules.Values, v => Assert.InRange(v, 0, 100));
    }
}
