namespace SY.Optimizer.Core.Models;

/// <summary>A proposed, allow-listed fix for a finding. Never executed without user approval.</summary>
public sealed record FixProposal(string ActionId, IReadOnlyDictionary<string, string> Parameters)
{
    public static FixProposal Of(string actionId, params (string Key, string Value)[] parameters) =>
        new(actionId, parameters.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal));
}

/// <summary>One diagnostic result shown to the user.</summary>
public sealed class Finding
{
    /// <summary>Stable identifier: rule id + subject key. Used to compare scans.</summary>
    public required string Id { get; init; }
    public required string RuleId { get; init; }
    public required ModuleKind Module { get; init; }
    public required Bi Title { get; init; }
    /// <summary>Plain-language explanation.</summary>
    public required Bi Explanation { get; init; }
    /// <summary>Where the data came from (WMI class, counter, registry key, log...).</summary>
    public required string Source { get; init; }
    public required Severity Severity { get; init; }
    public required Confidence Confidence { get; init; }
    public required Bi Recommendation { get; init; }
    public required Bi Risk { get; init; }
    public required Bi Impact { get; init; }
    public FixProposal? Fix { get; init; }
    /// <summary>Measured values supporting the finding (shown in technician mode and reports).</summary>
    public Dictionary<string, string> Evidence { get; init; } = new(StringComparer.Ordinal);
}

/// <summary>A data point the scanner could not collect or verify. Reported honestly instead of guessed.</summary>
public sealed record DataGap(ModuleKind Module, string Item, Bi Reason);
