using System.ComponentModel;
using System.Windows;
using SY.Optimizer.App.Infrastructure;
using SY.Optimizer.App.ViewModels;
using SY.Optimizer.Core.Execution;
using SY.Optimizer.Core.Models;

namespace SY.Optimizer.App.Views;

public partial class PlanWindow : Window
{
    readonly PlanViewModel _vm;

    public PlanWindow(PlanViewModel vm)
    {
        InitializeComponent();
        DataContext = _vm = vm;
        vm.CloseRequested += _ => Close();
        vm.PropertyChanged += OnVmChanged;
        UpdateButtons();
    }

    void OnVmChanged(object? s, PropertyChangedEventArgs e) { if (e.PropertyName == nameof(PlanViewModel.State)) UpdateButtons(); }

    void UpdateButtons()
    {
        ApproveButton.Visibility = _vm.State == PlanState.Review && _vm.Rows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        StopButton.Visibility = _vm.State == PlanState.Running ? Visibility.Visible : Visibility.Collapsed;
        CloseButton.Visibility = _vm.State == PlanState.Running ? Visibility.Collapsed : Visibility.Visible;
        CloseButton.Content = Loc.T(_vm.State == PlanState.Done ? "plan.close" : "plan.cancel");
        Progress.Visibility = _vm.State == PlanState.Review ? Visibility.Collapsed : Visibility.Visible;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_vm.State == PlanState.Running) e.Cancel = true; // never abandon a running action
        base.OnClosing(e);
    }

    /// <summary>Shows the review dialog and, after explicit approval, runs the plan. Returns the outcome or null if not run.</summary>
    public static PlanOutcome? ReviewAndRun(Window? owner, IReadOnlyList<PlanItem> items, IReadOnlyDictionary<string, string>? subjects = null, ScanMode? mode = null)
    {
        if (items.Count == 0) return null;
        var vm = new PlanViewModel(items, mode ?? App.Services.CurrentMode, subjects);
        var w = new PlanWindow(vm) { Owner = owner ?? Application.Current.MainWindow };
        w.ShowDialog();
        return vm.Outcome;
    }
}
