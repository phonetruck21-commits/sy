using SY.Optimizer.Core.Models;

namespace SY.Optimizer.Core.Execution;

public sealed record ActionRequest(string ActionId, IReadOnlyDictionary<string, string> Parameters)
{
    public static ActionRequest From(FixProposal fix) => new(fix.ActionId, fix.Parameters);
}

public enum ActionStatus { Succeeded, Failed, Cancelled, Skipped }

public sealed record ActionResult
{
    public required ActionStatus Status { get; init; }
    public string Output { get; init; } = "";
    public string? Error { get; init; }
    public int? ExitCode { get; init; }
    /// <summary>Serialized original state used to undo the action (null = cannot undo).</summary>
    public string? UndoState { get; init; }
    public ulong BytesFreed { get; init; }
    public TimeSpan Duration { get; init; }

    public static ActionResult Ok(string output = "", string? undo = null, ulong freed = 0) => new() { Status = ActionStatus.Succeeded, Output = output, UndoState = undo, BytesFreed = freed };
    public static ActionResult Fail(string error, string output = "", int? exit = null) => new() { Status = ActionStatus.Failed, Error = error, Output = output, ExitCode = exit };
}

/// <summary>Executes allow-listed actions. Implementations must re-validate every request against <see cref="Actions.ActionCatalog"/>.</summary>
public interface IActionExecutor
{
    Task<ActionResult> ExecuteAsync(ActionRequest request, CancellationToken ct);
    Task<ActionResult> UndoAsync(string actionId, string undoState, CancellationToken ct);
}

/// <summary>A record of a change made to the computer (restore center).</summary>
public sealed class JournalEntry
{
    public long Id { get; set; }
    public string BatchId { get; set; } = "";
    public DateTimeOffset Timestamp { get; set; }
    public string ActionId { get; set; } = "";
    public string Title { get; set; } = "";
    public string Command { get; set; } = "";
    public string ParametersJson { get; set; } = "{}";
    public ActionStatus Status { get; set; }
    public string Output { get; set; } = "";
    public string? Error { get; set; }
    public Reversibility Reversibility { get; set; }
    public string? UndoState { get; set; }
    public bool Undone { get; set; }
    public DateTimeOffset? UndoneAt { get; set; }
    public ulong BytesFreed { get; set; }
    public string? FindingId { get; set; }
    public bool CanUndo => !Undone && Status == ActionStatus.Succeeded && UndoState is not null && Reversibility is Reversibility.Reversible or Reversibility.PartiallyReversible;
}

public interface IJournal
{
    Task<long> AddAsync(JournalEntry entry);
    Task MarkUndoneAsync(long id, DateTimeOffset when);
    Task<IReadOnlyList<JournalEntry>> ListAsync(int limit = 500);
}
