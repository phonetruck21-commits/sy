using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SY.Optimizer.App.Infrastructure;
using SY.Optimizer.Core.Actions;
using SY.Optimizer.Core.Diagnostics;
using SY.Optimizer.Core.Execution;
using SY.Optimizer.Core.Models;
using SY.Optimizer.Windows.Execution;

namespace SY.Optimizer.App.ViewModels;

public sealed partial class PlanRow : ObservableObject
{
    public required PlanItem Item { get; init; }
    public required ActionDefinition Def { get; init; }
    public required string Command { get; init; }
    public string? Subject { get; init; }
    public bool NeedsAdmin { get; init; }
    public bool Irreversible => Def.Reversibility == Reversibility.Irreversible;
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private string _output = "";
    [ObservableProperty] private bool _failed;
    [ObservableProperty] private bool _succeeded;
}

public enum PlanState { Review, Running, Done }

/// <summary>Review → approve → run → results. Nothing runs before the user presses the approve button.</summary>
public sealed partial class PlanViewModel : ObservableObject
{
    readonly ScanMode _mode;
    CancellationTokenSource? _stop;
    public ObservableCollection<PlanRow> Rows { get; } = new();
    public List<string> ValidationErrors { get; } = new();
    public bool HasSignificant { get; }
    public bool HasIrreversible { get; }
    public bool HasAdmin { get; }
    public bool HasReboot { get; }
    public PlanOutcome? Outcome { get; private set; }
    public event Action<bool?>? CloseRequested;

    [ObservableProperty] private PlanState _state = PlanState.Review;
    [ObservableProperty] private bool _createRestorePoint;
    [ObservableProperty] private string _progressText = "";
    [ObservableProperty] private int _progressPercent;
    [ObservableProperty] private string _summary = "";

    public PlanViewModel(IReadOnlyList<PlanItem> items, ScanMode mode, IReadOnlyDictionary<string, string>? subjects = null)
    {
        _mode = mode;
        foreach (var it in items)
        {
            var v = ActionCatalog.Validate(it.Request.ActionId, it.Request.Parameters, mode);
            if (!v.Ok) { ValidationErrors.Add($"{it.Request.ActionId}: {v.Error}"); continue; }
            var def = ActionCatalog.Get(it.Request.ActionId)!;
            Rows.Add(new PlanRow
            {
                Item = it, Def = def, Command = def.RenderCommand(Shorten(it.Request.Parameters)),
                Subject = it.FindingId is not null && subjects?.TryGetValue(it.FindingId, out var s) == true ? s : null,
                NeedsAdmin = WindowsActionExecutor.NeedsAdmin(it.Request),
            });
        }
        HasSignificant = Rows.Any(r => r.Def.Significant);
        HasIrreversible = Rows.Any(r => r.Irreversible);
        HasAdmin = Rows.Any(r => r.NeedsAdmin) && !App.Services.IsElevated;
        HasReboot = Rows.Any(r => r.Def.Reboot != RebootNeed.No);
        CreateRestorePoint = HasSignificant && App.Services.Settings.CreateRestorePointBeforeFixes;
    }

    static IReadOnlyDictionary<string, string> Shorten(IReadOnlyDictionary<string, string> p) => p.ToDictionary(kv => kv.Key, kv =>
    {
        if (kv.Key == "paths") { var n = kv.Value.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length; return n.ToString(); }
        return kv.Value;
    }).Concat(p.ContainsKey("paths") ? new[] { new KeyValuePair<string, string>("count", p["paths"].Split('\n', StringSplitOptions.RemoveEmptyEntries).Length.ToString()) } : Array.Empty<KeyValuePair<string, string>>())
      .GroupBy(kv => kv.Key).ToDictionary(g => g.Key, g => g.Last().Value);

    [RelayCommand]
    private async Task Approve()
    {
        if (State != PlanState.Review || Rows.Count == 0) return;
        State = PlanState.Running;
        _stop = new CancellationTokenSource();
        var runner = App.Services.CreateRunner(_mode);
        var progress = new Progress<PlanProgress>(p =>
        {
            ProgressPercent = (int)(100.0 * (p.Index + (p.Status is null ? 0 : 1)) / Math.Max(1, p.Total));
            ProgressText = $"{p.Index + 1}/{p.Total} · {Loc.T(p.Title)}";
            if (p.Index < Rows.Count)
            {
                var row = Rows[p.Index];
                row.Status = p.Status is null ? "…" : p.Status.Value.ToString();
            }
        });
        try
        {
            Outcome = await runner.RunAsync(Rows.Select(r => r.Item).ToList(), _mode, CreateRestorePoint, progress, CancellationToken.None, _stop.Token);
        }
        catch (Exception ex)
        {
            Summary = $"{Loc.T("common.error")}: {ex.Message}";
            State = PlanState.Done;
            return;
        }
        // Map journal entries back to rows (restore point entry, if any, comes first and is not a row).
        var entries = Outcome.Entries.Where(e => e.ActionId != "restorepoint.create" || Rows.Any(r => r.Def.Id == "restorepoint.create")).ToList();
        for (int i = 0; i < Rows.Count; i++)
        {
            if (i >= entries.Count) { Rows[i].Status = Loc.I.Lang == Lang.He ? "לא בוצע" : "Not run"; continue; }
            var e = entries[i];
            Rows[i].Status = e.Status switch { ActionStatus.Succeeded => Loc.I.Lang == Lang.He ? "הצליח" : "Succeeded", ActionStatus.Failed => Loc.I.Lang == Lang.He ? "נכשל" : "Failed", ActionStatus.Cancelled => Loc.I.Lang == Lang.He ? "בוטל" : "Cancelled", _ => e.Status.ToString() };
            Rows[i].Output = string.IsNullOrWhiteSpace(e.Error) ? e.Output : $"{e.Error}\n{e.Output}".Trim();
            Rows[i].Failed = e.Status == ActionStatus.Failed;
            Rows[i].Succeeded = e.Status == ActionStatus.Succeeded;
        }
        var ok = Outcome.Entries.Count(e => e.Status == ActionStatus.Succeeded);
        var lines = new List<string> { Loc.I.Lang == Lang.He ? $"{ok} פעולות הצליחו מתוך {Outcome.Entries.Count}." : $"{ok} of {Outcome.Entries.Count} actions succeeded." };
        if (Outcome.BytesFreed > 0) lines.Add($"{Loc.T("plan.freed")}: {Fmt.Bytes(Outcome.BytesFreed)}");
        if (Outcome.StoppedOnFailure) lines.Add(Loc.T("plan.stoppedOnFailure"));
        if (Outcome.RestorePointNote is not null) lines.Add((Loc.I.Lang == Lang.He ? "נקודת שחזור: " : "Restore point: ") + Outcome.RestorePointNote);
        if (Rows.Any(r => r.Succeeded && r.Def.Reboot == RebootNeed.Yes)) lines.Add(Loc.T("plan.reboot"));
        Summary = string.Join("\n", lines);
        ProgressPercent = 100;
        State = PlanState.Done;
        App.Services.Notify(Outcome.AllSucceeded ? Severity.Info : Severity.Medium, new Bi(
            $"בוצעו {ok}/{Outcome.Entries.Count} פעולות" + (Outcome.BytesFreed > 0 ? $", פונו {Fmt.Bytes(Outcome.BytesFreed)}" : ""),
            $"{ok}/{Outcome.Entries.Count} actions completed" + (Outcome.BytesFreed > 0 ? $", {Fmt.Bytes(Outcome.BytesFreed)} freed" : "")));
        App.Services.RaiseJournalChanged();
    }

    [RelayCommand]
    private void StopAfterCurrent() => _stop?.Cancel();

    [RelayCommand]
    private void Cancel()
    {
        if (State == PlanState.Running) return;
        CloseRequested?.Invoke(State == PlanState.Done);
    }
}
