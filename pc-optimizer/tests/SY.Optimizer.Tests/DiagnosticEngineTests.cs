using SY.Optimizer.Core.Diagnostics;
using SY.Optimizer.Core.Models;
using SY.Optimizer.Core.Snapshot;

namespace SY.Optimizer.Tests;

public class DiagnosticEngineTests
{
    const ulong GB = 1024UL * 1024 * 1024;

    [Fact]
    public void EmptySnapshot_ProducesNoFindings_AndNoRuleErrors()
    {
        var r = new DiagnosticEngine().Analyze(new SystemSnapshot());
        Assert.Empty(r.RuleErrors);
        Assert.Empty(r.Findings);
        Assert.Equal(100, r.Score.Overall);
    }

    [Fact]
    public void LowSystemDrive_IsHighSeverity()
    {
        var s = new SystemSnapshot { Storage = new StorageData { Volumes = { new VolumeInfo { Name = "C:", DriveType = "Fixed", IsSystem = true, TotalBytes = 256 * GB, FreeBytes = 5 * GB } } } };
        var f = Assert.Single(new DiagnosticEngine().Analyze(s).Findings, f => f.RuleId == "storage.lowFree");
        Assert.Equal(Severity.High, f.Severity);
    }

    [Fact]
    public void HealthySystemDrive_NoFinding()
    {
        var s = new SystemSnapshot { Storage = new StorageData { Volumes = { new VolumeInfo { Name = "C:", DriveType = "Fixed", IsSystem = true, TotalBytes = 512 * GB, FreeBytes = 300 * GB } } } };
        Assert.DoesNotContain(new DiagnosticEngine().Analyze(s).Findings, f => f.RuleId == "storage.lowFree");
    }

    [Fact]
    public void DefenderOff_NoOtherAv_IsCritical_AndHasNoAutoFix()
    {
        var s = new SystemSnapshot { Security = new SecurityData { Defender = new DefenderStatus { RealTimeProtection = false, AntivirusEnabled = true } } };
        var f = Assert.Single(new DiagnosticEngine().Analyze(s).Findings, f => f.RuleId == "sec.av.none");
        Assert.Equal(Severity.Critical, f.Severity);
        Assert.Null(f.Fix);
    }

    [Fact]
    public void EveryFinding_IsComplete_AndFixesAreAllowListed()
    {
        var s = new SystemSnapshot
        {
            Storage = new StorageData { Volumes = { new VolumeInfo { Name = "C:", DriveType = "Fixed", IsSystem = true, TotalBytes = 128 * GB, FreeBytes = 3 * GB } } },
            Security = new SecurityData { Defender = new DefenderStatus { RealTimeProtection = true, AntivirusEnabled = true, SignatureAgeDays = 9, QuickScanAgeDays = 30 } },
        };
        var r = new DiagnosticEngine().Analyze(s);
        Assert.NotEmpty(r.Findings);
        foreach (var f in r.Findings)
        {
            Assert.False(string.IsNullOrWhiteSpace(f.Title.He)); Assert.False(string.IsNullOrWhiteSpace(f.Title.En));
            Assert.False(string.IsNullOrWhiteSpace(f.Explanation.He)); Assert.False(string.IsNullOrWhiteSpace(f.Source));
            Assert.False(string.IsNullOrWhiteSpace(f.Recommendation.He)); Assert.False(string.IsNullOrWhiteSpace(f.Risk.He)); Assert.False(string.IsNullOrWhiteSpace(f.Impact.He));
            if (f.Fix is { } fix) Assert.True(SY.Optimizer.Core.Actions.ActionCatalog.Validate(fix.ActionId, fix.Parameters).Ok, $"{f.Id} → {fix.ActionId}");
        }
    }

    [Fact]
    public void ThrowingRule_IsReported_NotFatal()
    {
        var r = new DiagnosticEngine(new IRuleSet[] { new Boom() }).Analyze(new SystemSnapshot());
        Assert.Single(r.RuleErrors);
    }

    [Fact]
    public void Gaps_AreDeduplicated()
    {
        var s = new SystemSnapshot();
        s.Gap(ModuleKind.Hardware, "Temperature", "לא זמין", "Not available");
        s.Gap(ModuleKind.Hardware, "Temperature", "לא זמין", "Not available");
        Assert.Single(new DiagnosticEngine().Analyze(s).Gaps, g => g.Item == "Temperature");
    }

    sealed class Boom : IRuleSet
    {
        public ModuleKind Module => ModuleKind.System;
        public IEnumerable<Finding> Evaluate(SystemSnapshot s, DateTimeOffset now) => throw new InvalidOperationException("boom");
    }
}
