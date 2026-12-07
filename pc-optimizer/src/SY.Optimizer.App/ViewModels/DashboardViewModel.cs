using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SY.Optimizer.App.Infrastructure;
using SY.Optimizer.Core.Diagnostics;
using SY.Optimizer.Core.Models;
using SY.Optimizer.Windows;

namespace SY.Optimizer.App.ViewModels;

public sealed record ModuleTile(ModuleKind Module, int Score, int Findings);

public sealed partial class DashboardViewModel : PageViewModel
{
    readonly MainViewModel _main;
    readonly DispatcherTimer _timer;
    readonly Queue<double> _cpu = new(), _mem = new();
    const int Points = 60;
    CancellationTokenSource? _cts;

    [ObservableProperty] private bool _isScanning;
    [ObservableProperty] private int _progress;
    [ObservableProperty] private string _step = "";
    [ObservableProperty] private int? _score;
    [ObservableProperty] private string _grade = "";
    [ObservableProperty] private bool _hasResult;
    [ObservableProperty] private string _lastScanText = "";
    [ObservableProperty] private string _countsText = "";
    [ObservableProperty] private string _gapsText = "";
    [ObservableProperty] private PointCollection _cpuPoints = new();
    [ObservableProperty] private PointCollection _memPoints = new();
    [ObservableProperty] private string _cpuNow = "";
    [ObservableProperty] private string _memNow = "";
    [ObservableProperty] private ScanMode _mode;
    public ObservableCollection<ModuleTile> Modules { get; } = new();
    public bool IsElevated => App.Services.IsElevated;

    public bool IsQuick { get => Mode == ScanMode.Quick; set { if (value) Mode = ScanMode.Quick; } }
    public bool IsDeep { get => Mode == ScanMode.Deep; set { if (value) Mode = ScanMode.Deep; } }
    public bool IsPro { get => Mode == ScanMode.Pro; set { if (value) Mode = ScanMode.Pro; } }
    public string ModeDescription => Loc.T(Mode switch { ScanMode.Deep => "scan.mode.deep.desc", ScanMode.Pro => "scan.mode.pro.desc", _ => "scan.mode.quick.desc" });

    partial void OnModeChanged(ScanMode value)
    {
        App.Services.CurrentMode = value;
        OnPropertyChanged(nameof(IsQuick)); OnPropertyChanged(nameof(IsDeep)); OnPropertyChanged(nameof(IsPro)); OnPropertyChanged(nameof(ModeDescription));
    }

    public DashboardViewModel(MainViewModel main)
    {
        _main = main;
        _mode = App.Services.CurrentMode;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => SampleLive();
        _timer.Start();
        SampleLive();
        Refresh();
    }

    void SampleLive()
    {
        var (cpu, mem, used, total) = App.Services.Live.Sample();
        Push(_cpu, cpu); Push(_mem, mem);
        CpuPoints = ToPoints(_cpu); MemPoints = ToPoints(_mem);
        CpuNow = $"{cpu:0}%";
        MemNow = $"{mem:0}% · {Fmt.Bytes(used)} / {Fmt.Bytes(total)}";
    }

    static void Push(Queue<double> q, double v) { q.Enqueue(v); while (q.Count > Points) q.Dequeue(); }

    static PointCollection ToPoints(Queue<double> q)
    {
        const double w = 260, h = 56;
        var pts = new PointCollection();
        int i = Points - q.Count;
        foreach (var v in q) { pts.Add(new Point(i * w / (Points - 1), h - v / 100.0 * h)); i++; }
        pts.Freeze();
        return pts;
    }

    public override void Refresh()
    {
        var r = App.Services.LastRecord ?? App.Services.History.ListScans(Environment.MachineName, 1).FirstOrDefault();
        HasResult = r is not null;
        Modules.Clear();
        if (r is null) { Score = null; Grade = ""; LastScanText = Loc.T("scan.noScanYet"); CountsText = ""; GapsText = ""; return; }
        Score = r.Metrics.Score;
        Grade = Loc.T(HealthScore.GradeOf(r.Metrics.Score));
        LastScanText = $"{Loc.T("scan.lastScan")}: {r.Timestamp.LocalDateTime:g} · {Loc.T(Labels.Of(r.Mode))}";
        var he = Loc.I.Lang == Lang.He;
        CountsText = he ? $"{r.Findings.Count} ממצאים · {r.Metrics.CriticalCount} קריטיים · {r.Metrics.HighCount} בחומרה גבוהה"
                        : $"{r.Findings.Count} findings · {r.Metrics.CriticalCount} critical · {r.Metrics.HighCount} high";
        GapsText = r.Gaps.Count > 0 ? (he ? $"{r.Gaps.Count} נתונים לא נאספו או לא ניתנים לאימות (פירוט במסך המודולים)" : $"{r.Gaps.Count} items not collected or not verifiable (see Modules)") : "";
        var scores = HealthScore.Compute(r.Findings).Modules;
        foreach (var m in Enum.GetValues<ModuleKind>())
            Modules.Add(new ModuleTile(m, scores.TryGetValue(m, out var s) ? s : 100, r.Findings.Count(f => f.Module == m)));
    }

    [RelayCommand]
    public async Task Scan()
    {
        if (IsScanning) return;
        IsScanning = true; Progress = 0; Step = "";
        _cts = new CancellationTokenSource();
        var settings = App.Services.Settings;
        var progress = new Progress<Windows.Collectors.ScanProgress>(p => { Progress = p.Percent; Step = Loc.T(p.Step); });
        try
        {
            var outcome = await Task.Run(() => App.Services.Scanner.ScanAsync(new ScanOptions(Mode, settings.SampleSeconds, settings.LargeScanRoot, settings.IncludeDuplicateScanInDeep), progress, _cts.Token));
            App.Services.CompleteScan(outcome);
            if (outcome.Cancelled) Step = Loc.T("scan.cancelled");
            Refresh();
        }
        catch (Exception ex)
        {
            Step = $"{Loc.T("common.error")}: {ex.Message}";
            SY.Optimizer.Windows.Infrastructure.Log.Error("Scan failed", ex);
        }
        finally { IsScanning = false; _cts = null; }
    }

    [RelayCommand]
    private void Stop() => _cts?.Cancel();

    [RelayCommand]
    private void ViewPlan() => _main.Navigate("nav.plan");

    [RelayCommand]
    private void RestartAsAdmin()
    {
        try
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" });
            Application.Current.Shutdown();
        }
        catch (System.ComponentModel.Win32Exception) { /* UAC declined – keep running */ }
    }
}
