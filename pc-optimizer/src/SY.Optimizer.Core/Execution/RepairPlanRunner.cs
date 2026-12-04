using System.Text.Json;
using SY.Optimizer.Core.Actions;
using SY.Optimizer.Core.Models;

namespace SY.Optimizer.Core.Execution;

public sealed record PlanItem(ActionRequest Request, string? FindingId = null);

public sealed record PlanProgress(int Index, int Total, string ActionId, Bi Title, ActionStatus? Status);

public sealed class PlanOutcome
{
    public string BatchId { get; init; } = "";
    public List<JournalEntry> Entries { get; } = new();
    public bool StoppedOnFailure { get; set; }
    public bool Cancelled { get; set; }
    public string? RestorePointNote { get; set; }
    public List<string> ValidationErrors { get; } = new();
    public ulong BytesFreed => Entries.Aggregate(0UL, (a, e) => a + e.BytesFreed);
    public bool AllSucceeded => !StoppedOnFailure && !Cancelled && ValidationErrors.Count == 0 && Entries.All(e => e.Status == ActionStatus.Succeeded);
}

/// <summary>
/// Executes an approved treatment plan sequentially:
///  1. validates every item against the allow-list before anything runs (all-or-nothing validation);
///  2. creates a restore point first when the plan contains significant changes;
///  3. journals every step (command, time, result, undo state);
///  4. stops at the first failure and reports it; honours cancellation between steps.
/// </summary>
public sealed class RepairPlanRunner
{
    readonly IActionExecutor _executor;
    readonly IJournal _journal;
    readonly Func<DateTimeOffset> _clock;

    public RepairPlanRunner(IActionExecutor executor, IJournal journal, Func<DateTimeOffset>? clock = null)
    {
        _executor = executor; _journal = journal; _clock = clock ?? (() => DateTimeOffset.Now);
    }

    /// <param name="ct">Cancels immediately, including the running action.</param>
    /// <param name="stopAfterCurrent">Graceful stop: lets the running action finish, then stops the sequence.</param>
    public async Task<PlanOutcome> RunAsync(IReadOnlyList<PlanItem> plan, ScanMode mode, bool createRestorePoint, IProgress<PlanProgress>? progress, CancellationToken ct, CancellationToken stopAfterCurrent = default)
    {
        var outcome = new PlanOutcome { BatchId = Guid.NewGuid().ToString("N")[..12] };
        foreach (var item in plan)
        {
            var v = ActionCatalog.Validate(item.Request.ActionId, item.Request.Parameters, mode);
            if (!v.Ok) outcome.ValidationErrors.Add($"{item.Request.ActionId}: {v.Error}");
        }
        if (outcome.ValidationErrors.Count > 0) return outcome;

        var defs = plan.Select(p => ActionCatalog.Get(p.Request.ActionId)!).ToList();
        if (createRestorePoint && defs.Any(d => d.Significant) && !plan.Any(p => p.Request.ActionId == "restorepoint.create"))
        {
            var rp = await RunOne(new PlanItem(new ActionRequest("restorepoint.create", new Dictionary<string, string>())), outcome.BatchId, ct);
            outcome.Entries.Add(rp);
            outcome.RestorePointNote = rp.Status == ActionStatus.Succeeded ? null : rp.Error;
            // A failed restore point is reported but does not block: Windows may refuse due to its 24h frequency limit or disabled protection.
        }

        for (var i = 0; i < plan.Count; i++)
        {
            if (ct.IsCancellationRequested || stopAfterCurrent.IsCancellationRequested) { outcome.Cancelled = true; break; }
            var def = defs[i];
            progress?.Report(new PlanProgress(i, plan.Count, def.Id, def.Title, null));
            var entry = await RunOne(plan[i], outcome.BatchId, ct);
            outcome.Entries.Add(entry);
            progress?.Report(new PlanProgress(i, plan.Count, def.Id, def.Title, entry.Status));
            if (entry.Status == ActionStatus.Cancelled) { outcome.Cancelled = true; break; }
            if (entry.Status == ActionStatus.Failed) { outcome.StoppedOnFailure = true; break; }
        }
        return outcome;
    }

    async Task<JournalEntry> RunOne(PlanItem item, string batch, CancellationToken ct)
    {
        var def = ActionCatalog.Get(item.Request.ActionId)!;
        var started = _clock();
        ActionResult result;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(def.Timeout);
            result = await _executor.ExecuteAsync(item.Request, timeout.Token);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            result = new ActionResult { Status = ActionStatus.Cancelled, Error = "Cancelled by user" };
        }
        catch (OperationCanceledException)
        {
            result = ActionResult.Fail($"Timed out after {def.Timeout.TotalMinutes:0} min");
        }
        catch (Exception ex)
        {
            result = ActionResult.Fail(ex.Message);
        }
        var entry = new JournalEntry
        {
            BatchId = batch, Timestamp = started, ActionId = def.Id, Title = def.Title.He,
            Command = def.RenderCommand(DisplayParams(item.Request.Parameters)),
            ParametersJson = JsonSerializer.Serialize(item.Request.Parameters),
            Status = result.Status, Output = Truncate(result.Output, 20_000), Error = result.Error,
            Reversibility = def.Reversibility, UndoState = result.UndoState, BytesFreed = result.BytesFreed, FindingId = item.FindingId,
        };
        entry.Id = await _journal.AddAsync(entry);
        return entry;
    }

    public async Task<ActionResult> UndoAsync(JournalEntry entry, CancellationToken ct)
    {
        if (!entry.CanUndo) return ActionResult.Fail("This action cannot be undone.");
        var r = await _executor.UndoAsync(entry.ActionId, entry.UndoState!, ct);
        if (r.Status == ActionStatus.Succeeded) { await _journal.MarkUndoneAsync(entry.Id, _clock()); entry.Undone = true; }
        return r;
    }

    static IReadOnlyDictionary<string, string> DisplayParams(IReadOnlyDictionary<string, string> p)
    {
        var d = p.ToDictionary(k => k.Key, v => v.Value);
        if (d.TryGetValue("paths", out var paths)) d["count"] = paths.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length.ToString();
        return d;
    }

    static string Truncate(string s, int max) => s.Length <= max ? s : s[..max] + "\n…";
}
