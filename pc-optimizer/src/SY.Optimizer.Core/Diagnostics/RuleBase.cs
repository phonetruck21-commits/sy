using SY.Optimizer.Core.Models;
using SY.Optimizer.Core.Snapshot;

namespace SY.Optimizer.Core.Diagnostics;

public interface IRuleSet
{
    ModuleKind Module { get; }
    IEnumerable<Finding> Evaluate(SystemSnapshot s, DateTimeOffset now);
}

internal static class F
{
    public static Finding Make(string ruleId, string subject, ModuleKind module, Severity severity, Confidence confidence, string source,
        Bi title, Bi explanation, Bi recommendation, Bi risk, Bi impact, FixProposal? fix = null, params (string Key, string Value)[] evidence)
    {
        var f = new Finding
        {
            Id = string.IsNullOrEmpty(subject) ? ruleId : $"{ruleId}:{subject}",
            RuleId = ruleId, Module = module, Severity = severity, Confidence = confidence, Source = source,
            Title = title, Explanation = explanation, Recommendation = recommendation, Risk = risk, Impact = impact, Fix = fix,
        };
        foreach (var (k, v) in evidence) f.Evidence[k] = v;
        return f;
    }

    public static readonly Bi NoChangeRisk = new("אין סיכון – המלצה בלבד.", "No risk – recommendation only.");
}
