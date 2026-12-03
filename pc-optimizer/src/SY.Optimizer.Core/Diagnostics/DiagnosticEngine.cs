using SY.Optimizer.Core.Diagnostics.Rules;
using SY.Optimizer.Core.Models;
using SY.Optimizer.Core.Snapshot;

namespace SY.Optimizer.Core.Diagnostics;

public sealed class DiagnosticResult
{
    public required List<Finding> Findings { get; init; }
    public required HealthScore.Result Score { get; init; }
    public required List<DataGap> Gaps { get; init; }
    public List<string> RuleErrors { get; init; } = new();
}

/// <summary>Runs every rule set over a snapshot. Rules never change the system.</summary>
public sealed class DiagnosticEngine
{
    readonly IReadOnlyList<IRuleSet> _rules;

    public DiagnosticEngine(IEnumerable<IRuleSet>? rules = null)
    {
        _rules = rules?.ToList() ?? new List<IRuleSet>
        {
            new SystemRules(), new PerformanceRules(), new StartupRules(), new StorageRules(), new SoftwareRules(),
            new SecurityRules(), new BackupRules(), new HardwareRules(), new NetworkRules(), new EventRules(), new CorrelationRules(),
        };
    }

    public DiagnosticResult Analyze(SystemSnapshot snapshot, DateTimeOffset? now = null)
    {
        var at = now ?? DateTimeOffset.Now;
        var findings = new List<Finding>();
        var errors = new List<string>();
        foreach (var rule in _rules)
        {
            try { findings.AddRange(rule.Evaluate(snapshot, at)); }
            catch (Exception ex) { errors.Add($"{rule.GetType().Name}: {ex.Message}"); }
        }
        // De-duplicate by id (keep the most severe) and order by severity then confidence.
        var unique = findings.GroupBy(f => f.Id).Select(g => g.OrderByDescending(f => f.Severity).First())
            .OrderByDescending(f => f.Severity).ThenByDescending(f => f.Confidence).ThenBy(f => f.Module).ToList();
        return new DiagnosticResult
        {
            Findings = unique,
            Score = HealthScore.Compute(unique),
            Gaps = snapshot.Gaps.DistinctBy(g => (g.Module, g.Item)).ToList(),
            RuleErrors = errors,
        };
    }
}
