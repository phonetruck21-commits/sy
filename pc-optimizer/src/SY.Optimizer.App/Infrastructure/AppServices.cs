using SY.Optimizer.Core.Execution;
using SY.Optimizer.Core.History;
using SY.Optimizer.Core.Models;
using SY.Optimizer.Core.Snapshot;
using SY.Optimizer.Data;
using SY.Optimizer.Windows;
using SY.Optimizer.Windows.Execution;
using SY.Optimizer.Windows.Infrastructure;

namespace SY.Optimizer.App.Infrastructure;

/// <summary>Application-wide services and session state (the latest scan lives in memory only; history stores findings and metrics).</summary>
public sealed class AppServices : IAsyncDisposable
{
    public Database Db { get; }
    public HistoryStore History { get; }
    public SettingsStore SettingsStore { get; }
    public AppSettings Settings { get; private set; }
    public ScanService Scanner { get; } = new();
    public LiveMetrics Live { get; } = new();
    public DpapiProtector Secrets { get; } = new();
    public bool IsElevated { get; } = Env.IsElevated;

    public SystemSnapshot? LastSnapshot { get; private set; }
    public ScanRecord? LastRecord { get; private set; }
    public ScanMode CurrentMode { get; set; }

    public event Action? ScanCompleted;
    public event Action? NotificationsChanged;
    public event Action? JournalChanged;

    ElevatedClient? _elevated;
    readonly SemaphoreSlim _elevatedGate = new(1, 1);

    public AppServices()
    {
        Db = new Database(AppPaths.DatabasePath);
        History = new HistoryStore(Db);
        SettingsStore = new SettingsStore(Db);
        Settings = SettingsStore.Load();
        CurrentMode = Settings.DefaultMode;
    }

    public void SaveSettings() => SettingsStore.Save(Settings);

    public void Notify(Severity severity, Bi message)
    {
        History.AddNotification(severity, message);
        NotificationsChanged?.Invoke();
    }

    public int UnreadNotifications => History.ListNotifications(200).Count(n => !n.Read);

    /// <summary>Stores a completed scan: history, comparison with the previous scan, degradation alerts.</summary>
    public ScanRecord CompleteScan(ScanOutcome outcome)
    {
        var record = outcome.ToRecord(false, Settings.CustomerName);
        var previous = History.LatestScan(record.ComputerLabel);
        record.Id = History.SaveScan(record);
        if (previous is not null)
            foreach (var alert in DegradationDetector.Detect(previous, record)) Notify(alert.Severity, alert.Message);
        LastSnapshot = outcome.Snapshot;
        LastRecord = record;
        ScanCompleted?.Invoke();
        return record;
    }

    public void RaiseJournalChanged() => JournalChanged?.Invoke();

    async Task<ElevatedClient> GetElevatedAsync(CancellationToken ct)
    {
        await _elevatedGate.WaitAsync(ct);
        try
        {
            if (_elevated is { IsAlive: true }) return _elevated;
            if (_elevated is not null) await _elevated.DisposeAsync();
            _elevated = await ElevatedClient.StartAsync(ct);
            return _elevated;
        }
        finally { _elevatedGate.Release(); }
    }

    public IActionExecutor CreateExecutor(ScanMode mode) => new WindowsActionExecutor(mode, GetElevatedAsync);
    public RepairPlanRunner CreateRunner(ScanMode mode) => new(CreateExecutor(mode), History);

    public async ValueTask DisposeAsync()
    {
        if (_elevated is not null) await _elevated.DisposeAsync();
    }
}
