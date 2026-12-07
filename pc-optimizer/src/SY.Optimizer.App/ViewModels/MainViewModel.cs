using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SY.Optimizer.App.Infrastructure;
using SY.Optimizer.Core.Branding;
using SY.Optimizer.Core.Models;
using SY.Optimizer.Data;

namespace SY.Optimizer.App.ViewModels;

public abstract partial class PageViewModel : ObservableObject
{
    /// <summary>Called when the page is shown and after language changes.</summary>
    public virtual void Refresh() { }
}

public sealed partial class NavItem : ObservableObject
{
    public required string Key { get; init; }
    public required string Glyph { get; init; }
    public required Func<PageViewModel> Factory { get; init; }
    public PageViewModel? Instance { get; set; }
    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private int _badge;
}

public sealed partial class MainViewModel : ObservableObject
{
    public ObservableCollection<NavItem> Nav { get; }
    [ObservableProperty] private PageViewModel? _currentPage;
    [ObservableProperty] private int _unread;
    public string Version => $"v{Brand.Version}";
    public bool IsElevated => App.Services.IsElevated;

    public MainViewModel()
    {
        Nav = new()
        {
            new() { Key = "nav.dashboard", Glyph = "", Factory = () => new DashboardViewModel(this) },
            new() { Key = "nav.plan", Glyph = "", Factory = () => new FindingsViewModel(this) },
            new() { Key = "nav.modules", Glyph = "", Factory = () => new ModulesViewModel() },
            new() { Key = "nav.repair", Glyph = "", Factory = () => new RepairCenterViewModel() },
            new() { Key = "nav.history", Glyph = "", Factory = () => new HistoryViewModel() },
            new() { Key = "nav.undo", Glyph = "", Factory = () => new UndoViewModel() },
            new() { Key = "nav.reports", Glyph = "", Factory = () => new ReportsViewModel() },
            new() { Key = "nav.ai", Glyph = "", Factory = () => new AiViewModel() },
            new() { Key = "nav.notifications", Glyph = "", Factory = () => new NotificationsViewModel(this) },
            new() { Key = "nav.settings", Glyph = "", Factory = () => new SettingsViewModel(this) },
        };
        App.Services.NotificationsChanged += () => System.Windows.Application.Current.Dispatcher.Invoke(UpdateUnread);
        App.Services.ScanCompleted += () => System.Windows.Application.Current.Dispatcher.Invoke(() => Nav[1].Badge = App.Services.LastRecord?.Findings.Count(f => f.Severity >= Severity.Medium) ?? 0);
        UpdateUnread();
        Navigate("nav.dashboard");
    }

    public void UpdateUnread() { Unread = App.Services.UnreadNotifications; Nav.First(n => n.Key == "nav.notifications").Badge = Unread; }

    [RelayCommand]
    public void Navigate(string key)
    {
        var item = Nav.FirstOrDefault(n => n.Key == key);
        if (item is null) return;
        foreach (var n in Nav) n.IsSelected = n == item;
        item.Instance ??= item.Factory();
        item.Instance.Refresh();
        CurrentPage = item.Instance;
    }

    public DashboardViewModel Dashboard => (DashboardViewModel)(Nav[0].Instance ??= Nav[0].Factory());

    [RelayCommand]
    public void ToggleLanguage() => SetLanguage(Loc.I.Lang == Lang.He ? Lang.En : Lang.He);

    public void SetLanguage(Lang lang)
    {
        Loc.I.Lang = lang;
        App.Services.Settings.Language = lang;
        App.Services.SaveSettings();
        // Re-template the current page so Bi converters re-evaluate.
        var page = CurrentPage;
        CurrentPage = null;
        page?.Refresh();
        CurrentPage = page;
    }

    [RelayCommand]
    public void ToggleTheme() => SetTheme(App.Services.Settings.Theme == ThemeKind.Dark ? ThemeKind.Light : ThemeKind.Dark);

    public void SetTheme(ThemeKind theme)
    {
        App.Services.Settings.Theme = theme;
        App.Services.SaveSettings();
        App.ApplyTheme(theme);
    }
}
