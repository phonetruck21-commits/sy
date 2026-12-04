using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SY.Optimizer.App.Infrastructure;
using SY.Optimizer.App.Views;
using SY.Optimizer.Core.Actions;
using SY.Optimizer.Core.Execution;
using SY.Optimizer.Core.Models;

namespace SY.Optimizer.App.ViewModels;

public sealed partial class FindingItem : ObservableObject
{
    public required Finding F { get; init; }
    public ActionDefinition? Action => F.Fix is null ? null : ActionCatalog.Get(F.Fix.ActionId);
    public bool CanFix => Action is not null && (!Action.ProOnly || App.Services.CurrentMode == ScanMode.Pro);
    public string FixCommand => Action?.RenderCommand(F.Fix!.Parameters) ?? "";
    public string EvidenceText => string.Join("  ·  ", F.Evidence.Select(kv => $"{kv.Key}: {kv.Value}"));
    public bool HasEvidence => F.Evidence.Count > 0;
    /// <summary>Recommended = reversible or non-invasive, not significant. Pre-selection is only a suggestion: nothing runs without the approval dialog.</summary>
    public bool IsRecommended => CanFix && Action!.Reversibility is Reversibility.Reversible or Reversibility.NotApplicable && !Action.Significant && F.Severity >= Severity.Low;
    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private bool _isSkipped;
    [ObservableProperty] private bool _isExpanded;
    [ObservableProperty] private string _status = "";

    partial void OnIsSelectedChanged(bool value) { if (value) IsSkipped = false; }
}

public sealed partial class FindingsViewModel : PageViewModel
{
    readonly MainViewModel _main;
    public ObservableCollection<FindingItem> Items { get; } = new();
    public ICollectionView View { get; }
    public List<object> ModuleFilters { get; } = new();
    [ObservableProperty] private object? _moduleFilter;
    [ObservableProperty] private int _selectedCount;
    [ObservableProperty] private bool _hasItems;
    long _loadedScanId = -1;

    public FindingsViewModel(MainViewModel main)
    {
        _main = main;
        View = CollectionViewSource.GetDefaultView(Items);
        View.Filter = o => ModuleFilter is not ModuleKind m || ((FindingItem)o).F.Module == m;
        ModuleFilters.Add(Loc.T("findings.all"));
        ModuleFilters.AddRange(Enum.GetValues<ModuleKind>().Cast<object>());
        _moduleFilter = ModuleFilters[0];
        App.Services.ScanCompleted += () => System.Windows.Application.Current.Dispatcher.Invoke(() => { _loadedScanId = -1; Refresh(); });
    }

    partial void OnModuleFilterChanged(object? value) => View.Refresh();

    public override void Refresh()
    {
        ModuleFilters[0] = Loc.T("findings.all");
        var r = App.Services.LastRecord;
        if (r is null || r.Id == _loadedScanId) { HasItems = Items.Count > 0; return; }
        _loadedScanId = r.Id;
        foreach (var i in Items) i.PropertyChanged -= ItemChanged;
        Items.Clear();
        foreach (var f in r.Findings) // already sorted by severity/confidence
        {
            var item = new FindingItem { F = f };
            item.IsSelected = item.IsRecommended;
            item.PropertyChanged += ItemChanged;
            Items.Add(item);
        }
        HasItems = Items.Count > 0;
        UpdateCount();
    }

    void ItemChanged(object? s, PropertyChangedEventArgs e) { if (e.PropertyName == nameof(FindingItem.IsSelected)) UpdateCount(); }
    void UpdateCount() => SelectedCount = Items.Count(i => i.IsSelected && i.CanFix);

    [RelayCommand] private void SelectRecommended() { foreach (var i in Items) i.IsSelected = i.IsRecommended; }
    [RelayCommand] private void ClearSelection() { foreach (var i in Items) i.IsSelected = false; }
    [RelayCommand] private void Skip(FindingItem item) { item.IsSelected = false; item.IsSkipped = true; item.Status = Loc.T("findings.skipped"); }
    [RelayCommand] private void Toggle(FindingItem item) => item.IsExpanded = !item.IsExpanded;

    [RelayCommand]
    private void ApplySelected()
    {
        var chosen = Items.Where(i => i.IsSelected && i.CanFix).ToList();
        if (chosen.Count == 0) return;
        // Same action+parameters requested by several findings runs once.
        var plan = chosen.GroupBy(i => (i.F.Fix!.ActionId, string.Join("|", i.F.Fix.Parameters.OrderBy(kv => kv.Key).Select(kv => kv.Key + "=" + kv.Value))))
                         .Select(g => new PlanItem(ActionRequest.From(g.First().F.Fix!), g.First().F.Id)).ToList();
        var subjects = chosen.ToDictionary(i => i.F.Id, i => Loc.T(i.F.Title));
        var outcome = PlanWindow.ReviewAndRun(null, plan, subjects);
        if (outcome is null) return;
        foreach (var e in outcome.Entries.Where(e => e.FindingId is not null))
            foreach (var item in Items.Where(i => i.F.Id == e.FindingId))
            {
                item.Status = e.Status == ActionStatus.Succeeded ? (Loc.I.Lang == Lang.He ? "✓ טופל" : "✓ Done") : (Loc.I.Lang == Lang.He ? "✗ נכשל" : "✗ Failed");
                if (e.Status == ActionStatus.Succeeded) item.IsSelected = false;
            }
    }

    [RelayCommand]
    private async Task Rescan()
    {
        _main.Navigate("nav.dashboard");
        await _main.Dashboard.Scan();
        _main.Navigate("nav.history");
    }
}
