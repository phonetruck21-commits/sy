using System.Collections.ObjectModel;
using System.Data;
using System.Diagnostics;
using System.Text;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using SY.Optimizer.Ai;
using SY.Optimizer.App.Infrastructure;
using SY.Optimizer.App.Views;
using SY.Optimizer.Core.Actions;
using SY.Optimizer.Core.Branding;
using SY.Optimizer.Core.Execution;
using SY.Optimizer.Core.History;
using SY.Optimizer.Core.Models;
using SY.Optimizer.Core.Privacy;
using SY.Optimizer.Data;
using SY.Optimizer.Reports;
using SY.Optimizer.Windows.Execution;

namespace SY.Optimizer.App.ViewModels;

// ============================================================== Modules
public sealed partial class ModulesViewModel : PageViewModel
{
    public List<ModuleKind> Modules { get; } = Enum.GetValues<ModuleKind>().ToList();
    [ObservableProperty] private ModuleKind _selected = ModuleKind.Performance;
    [ObservableProperty] private ModuleDetails? _details;
    [ObservableProperty] private List<Finding> _findings = new();
    [ObservableProperty] private List<DataGap> _gaps = new();
    [ObservableProperty] private bool _hasData;

    partial void OnSelectedChanged(ModuleKind value) => Refresh();

    public override void Refresh()
    {
        var s = App.Services.LastSnapshot;
        HasData = s is not null;
        Details = s is null ? null : SnapshotPresenter.For(Selected, s);
        Findings = App.Services.LastRecord?.Findings.Where(f => f.Module == Selected).ToList() ?? new();
        Gaps = App.Services.LastRecord?.Gaps.Where(g => g.Module == Selected).ToList() ?? new();
    }

    [RelayCommand]
    private void Apply(object? parameter)
    {
        if (parameter is not object[] { Length: 2 } args || args[0] is not DetailSection section || args[1] is not System.Collections.IList selected || section.BuildPlan is null) return;
        var rows = selected.OfType<DataRowView>().Select(v => v.Row).ToList();
        if (rows.Count == 0) { MessageBox.Show(Loc.I.Lang == Lang.He ? "בחר שורה אחת או יותר בטבלה." : "Select one or more rows in the table.", Loc.T("app.title")); return; }
        var plan = section.BuildPlan(rows);
        if (plan.Count == 0) return;
        PlanWindow.ReviewAndRun(null, plan);
    }
}

// ============================================================== Repair center
public sealed partial class ActionCard : ObservableObject
{
    public required ActionDefinition Def { get; init; }
    public bool NeedsDrive => Def.Parameters.Any(p => p.Name == "drive");
    public bool NeedsService => Def.Parameters.Any(p => p.Name == "name");
    public bool NeedsProfile => Def.Parameters.Any(p => p.Name == "profile");
    public List<string> Drives { get; } = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed).Select(d => d.Name[..1]).ToList();
    public List<string> Profiles { get; } = new() { "Domain", "Private", "Public" };
    public bool Available => !Def.ProOnly || App.Services.CurrentMode == ScanMode.Pro;
    [ObservableProperty] private string _drive = (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:")[..1];
    [ObservableProperty] private string _service = "";
    [ObservableProperty] private string _profile = "Public";

    public Dictionary<string, string> Params()
    {
        var p = new Dictionary<string, string>();
        if (NeedsDrive) p["drive"] = Drive;
        if (NeedsService) p["name"] = Service.Trim();
        if (NeedsProfile) p["profile"] = Profile;
        return p;
    }
}

public sealed partial class RepairCenterViewModel : PageViewModel
{
    static readonly string[] Ids =
    {
        "repair.sfc", "repair.dismScan", "repair.dismRestore", "repair.chkdskScan", "repair.chkdskSchedule", "repair.windowsUpdateReset",
        "repair.spoolerClear", "repair.spoolerRestart", "net.flushDns", "net.renewIp", "net.resetWinsock", "service.restart",
        "defender.quickScan", "defender.fullScan", "defender.updateSignatures", "firewall.enable", "restorepoint.create", "restore.enableProtection",
    };
    public ObservableCollection<ActionCard> Cards { get; } = new();

    public override void Refresh()
    {
        Cards.Clear();
        foreach (var id in Ids) if (ActionCatalog.Get(id) is { } d) Cards.Add(new ActionCard { Def = d });
    }

    [RelayCommand]
    private void Run(ActionCard card)
    {
        if (!card.Available) { MessageBox.Show(Loc.T("repair.proOnly"), Loc.T("app.title")); return; }
        PlanWindow.ReviewAndRun(null, new[] { new PlanItem(new ActionRequest(card.Def.Id, card.Params())) });
    }

    [RelayCommand]
    private void OpenEventViewer() => Process.Start(new ProcessStartInfo("eventvwr.msc") { UseShellExecute = true });
}

// ============================================================== History & before/after
public sealed partial class HistoryViewModel : PageViewModel
{
    public ObservableCollection<ScanRecord> Scans { get; } = new();
    [ObservableProperty] private ScanRecord? _before;
    [ObservableProperty] private ScanRecord? _after;
    [ObservableProperty] private ScanComparison? _comparison;

    public override void Refresh()
    {
        Scans.Clear();
        foreach (var s in App.Services.History.ListScans(null, 200)) Scans.Add(s);
        After = Scans.FirstOrDefault();
        Before = After is null ? null : Scans.Skip(1).FirstOrDefault(s => s.ComputerLabel == After.ComputerLabel);
        Compare();
    }

    [RelayCommand]
    private void Compare()
    {
        if (Before is null || After is null || Before.Id == After.Id) { Comparison = null; return; }
        // Load full records (list may hold summaries).
        var b = App.Services.History.GetScan(Before.Id); var a = App.Services.History.GetScan(After.Id);
        Comparison = b is null || a is null ? null : ScanComparison.Compare(b, a);
    }
}

// ============================================================== Undo / restore center
public sealed partial class JournalItem : ObservableObject
{
    public required JournalEntry E { get; init; }
    public bool CanUndo => E.CanUndo;
    public string When => E.Timestamp.LocalDateTime.ToString("g");
    public string Title => ActionCatalog.Get(E.ActionId)?.Title.Get(Loc.I.Lang) ?? E.Title;
}

public sealed partial class UndoViewModel : PageViewModel
{
    public ObservableCollection<JournalItem> Entries { get; } = new();
    [ObservableProperty] private bool _busy;

    public UndoViewModel() => App.Services.JournalChanged += () => Application.Current.Dispatcher.Invoke(Refresh);

    public override async void Refresh()
    {
        var list = await App.Services.History.ListAsync(500);
        Entries.Clear();
        foreach (var e in list) Entries.Add(new JournalItem { E = e });
    }

    [RelayCommand]
    private async Task Undo(JournalItem item)
    {
        if (!item.CanUndo || Busy) return;
        var def = ActionCatalog.Get(item.E.ActionId);
        var msg = $"{Loc.T("undo.confirm")}\n\n{item.Title}\n{item.E.Command}";
        if (MessageBox.Show(msg, Loc.T("undo.title"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        Busy = true;
        try
        {
            var runner = App.Services.CreateRunner(ScanMode.Pro);
            var r = await runner.UndoAsync(item.E, CancellationToken.None);
            MessageBox.Show(r.Status == ActionStatus.Succeeded ? r.Output : $"{Loc.T("common.error")}: {r.Error}", Loc.T("undo.title"), MessageBoxButton.OK,
                r.Status == ActionStatus.Succeeded ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        finally { Busy = false; Refresh(); }
    }

    [RelayCommand]
    private void OpenSystemRestore()
    {
        try { Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "rstrui.exe")) { UseShellExecute = true }); }
        catch (Exception ex) { MessageBox.Show(ex.Message, Loc.T("app.title")); }
    }
}

// ============================================================== Reports
public sealed partial class ReportsViewModel : PageViewModel
{
    public AppSettings S => App.Services.Settings;
    public ObservableCollection<ScanRecord> Scans { get; } = new();
    [ObservableProperty] private ScanRecord? _scan;
    [ObservableProperty] private string _notes = "";
    [ObservableProperty] private bool _pdf = true;
    [ObservableProperty] private bool _html = true;
    [ObservableProperty] private bool _json;
    [ObservableProperty] private bool _csv;
    [ObservableProperty] private bool _hebrew = true;
    [ObservableProperty] private string _status = "";

    public override void Refresh()
    {
        Hebrew = Loc.I.Lang == Lang.He;
        Scans.Clear();
        foreach (var s in App.Services.History.ListScans(null, 100)) Scans.Add(s);
        Scan = Scans.FirstOrDefault();
        OnPropertyChanged(nameof(S));
    }

    [RelayCommand]
    private async Task Export()
    {
        if (Scan is null) { Status = Loc.T("history.empty"); return; }
        App.Services.SaveSettings();
        var dlg = new OpenFolderDialog { InitialDirectory = AppPaths.ReportsDirectory, Title = Loc.T("reports.export") };
        if (dlg.ShowDialog() != true) return;
        var dir = dlg.FolderName;
        var full = App.Services.History.GetScan(Scan.Id) ?? Scan;
        var prev = App.Services.History.LatestScan(full.ComputerLabel, full.Id);
        var next = App.Services.History.ListScans(full.ComputerLabel, 200).Where(s => s.Timestamp > full.Timestamp).OrderBy(s => s.Timestamp).FirstOrDefault();
        var from = prev?.Timestamp ?? full.Timestamp;
        var journal = (await App.Services.History.ListAsync(2000)).Where(j => j.Timestamp >= from && (next is null || j.Timestamp <= next.Timestamp)).OrderBy(j => j.Timestamp).ToList();
        var model = new ReportModel
        {
            Lang = Hebrew ? Lang.He : Lang.En, Scan = full, Comparison = prev is null ? null : ScanComparison.Compare(App.Services.History.GetScan(prev.Id) ?? prev, full),
            Actions = journal, TechnicianName = S.TechnicianName, CustomerName = S.CustomerName, CustomerPhone = S.CustomerPhone, TicketNumber = S.TicketNumber,
            Notes = string.IsNullOrWhiteSpace(Notes) ? null : Notes, LogoPng = Logo(),
        };
        var stem = Path.Combine(dir, $"SY-Report-{Safe(full.ComputerLabel)}-{full.Timestamp:yyyyMMdd-HHmm}");
        var written = new List<string>();
        try
        {
            await Task.Run(() =>
            {
                if (Pdf) { File.WriteAllBytes(stem + ".pdf", PdfReportWriter.Render(model)); written.Add(stem + ".pdf"); }
                if (Html) { File.WriteAllText(stem + ".html", HtmlReportWriter.Render(model), new UTF8Encoding(false)); written.Add(stem + ".html"); }
                if (Json) { File.WriteAllText(stem + ".json", DataExport.ToJson(model), new UTF8Encoding(false)); written.Add(stem + ".json"); }
                if (Csv) { File.WriteAllBytes(stem + "-findings.csv", DataExport.FindingsCsv(model)); File.WriteAllBytes(stem + "-actions.csv", DataExport.ActionsCsv(model)); written.Add(stem + "-findings.csv"); }
            });
            Status = $"{Loc.T("reports.saved")}: {string.Join(", ", written.Select(Path.GetFileName))}";
            if (written.Count > 0) Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{written[0]}\"") { UseShellExecute = true });
        }
        catch (Exception ex) { Status = $"{Loc.T("common.error")}: {ex.Message}"; }
    }

    static string Safe(string s) => string.Concat(s.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));

    internal static byte[]? Logo()
    {
        var res = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/logo.png"));
        if (res is null) return null;
        using var ms = new MemoryStream(); res.Stream.CopyTo(ms); return ms.ToArray();
    }
}

// ============================================================== AI technician
public sealed partial class AiViewModel : PageViewModel
{
    [ObservableProperty] private string _localAdvice = "";
    [ObservableProperty] private string _cloudAdvice = "";
    [ObservableProperty] private string _question = "";
    [ObservableProperty] private bool _busy;
    [ObservableProperty] private string _providerText = "";
    [ObservableProperty] private List<string> _related = new();

    public override void Refresh()
    {
        var r = App.Services.LastRecord ?? (App.Services.History.ListScans(null, 1).FirstOrDefault() is { } last ? App.Services.History.GetScan(last.Id) : null);
        LocalAdvice = r is null ? Loc.T("findings.none") : LocalAdvisor.Advise(r, Loc.I.Lang);
        var st = App.Services.Settings;
        ProviderText = st.AiProvider == AiProviderKind.None ? Loc.T("ai.notConfigured") : $"{st.AiProvider} · {st.AiModel ?? "default"}" + (st.AiConsent ? "" : " · " + Loc.T("ai.noConsent"));
    }

    [RelayCommand]
    private async Task Ask()
    {
        var st = App.Services.Settings;
        var scan = App.Services.LastRecord ?? (App.Services.History.ListScans(null, 1).FirstOrDefault() is { } s ? App.Services.History.GetScan(s.Id) : null);
        if (scan is null) { CloudAdvice = Loc.T("findings.none"); return; }
        if (st.AiProvider == AiProviderKind.None) { CloudAdvice = Loc.T("ai.notConfigured"); return; }
        if (!st.AiConsent) { CloudAdvice = Loc.T("ai.noConsent"); return; }

        var redactor = new Redactor();
        redactor.AddKnown(Environment.MachineName, "<PC>");
        redactor.AddKnown(Environment.UserName, "<USER>");
        if (!string.IsNullOrWhiteSpace(st.CustomerName)) redactor.AddKnown(st.CustomerName, "<CUSTOMER>");
        if (!string.IsNullOrWhiteSpace(st.CustomerPhone)) redactor.AddKnown(st.CustomerPhone, "<PHONE>");
        if (!string.IsNullOrWhiteSpace(st.TechnicianName)) redactor.AddKnown(st.TechnicianName, "<TECH>");
        var context = AiContextBuilder.Build(scan, redactor, Loc.I.Lang, string.IsNullOrWhiteSpace(Question) ? null : redactor.Redact(Question));

        if (st.AiPreviewBeforeSend && !PreviewWindow.Confirm(context)) return;

        IAiProvider provider;
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
        var key = st.AiApiKeyProtected is null ? null : App.Services.Secrets.Unprotect(st.AiApiKeyProtected);
        switch (st.AiProvider)
        {
            case AiProviderKind.Claude when !string.IsNullOrEmpty(key): provider = new ClaudeProvider(key, st.AiModel); break;
            case AiProviderKind.OpenAI when !string.IsNullOrEmpty(key): provider = new OpenAiProvider(http, key, st.AiModel ?? "gpt-4.1", st.AiEndpoint); break;
            case AiProviderKind.Ollama: provider = new OllamaProvider(http, st.AiModel ?? "llama3.1", st.AiEndpoint); break;
            default: CloudAdvice = Loc.I.Lang == Lang.He ? "חסר מפתח API בהגדרות." : "API key missing in Settings."; return;
        }
        Busy = true; CloudAdvice = "…";
        try
        {
            var advisor = new AiAdvisor(provider, st.AiModel ?? "");
            var advice = await advisor.AdviseAsync(context, Loc.I.Lang, scan.Findings.Select(f => f.Id), st.AiConsent, CancellationToken.None);
            CloudAdvice = advice.Text;
            Related = scan.Findings.Where(f => advice.ReferencedFindingIds.Contains(f.Id)).Select(f => Loc.T(f.Title)).ToList();
        }
        catch (Exception ex) { CloudAdvice = $"{Loc.T("common.error")}: {ex.Message}"; }
        finally { Busy = false; }
    }
}

// ============================================================== Notifications
public sealed partial class NotificationsViewModel : PageViewModel
{
    readonly MainViewModel _main;
    public ObservableCollection<HistoryStore.Notification> Items { get; } = new();
    public NotificationsViewModel(MainViewModel main) => _main = main;

    public override void Refresh()
    {
        Items.Clear();
        foreach (var n in App.Services.History.ListNotifications(200)) Items.Add(n);
    }

    [RelayCommand]
    private void MarkAllRead()
    {
        App.Services.History.MarkAllNotificationsRead();
        _main.UpdateUnread();
        Refresh();
    }
}

// ============================================================== Settings
public sealed partial class SettingsViewModel : PageViewModel
{
    readonly MainViewModel _main;
    public AppSettings S => App.Services.Settings;
    public List<ScanMode> Modes { get; } = Enum.GetValues<ScanMode>().ToList();
    public List<AiProviderKind> Providers { get; } = Enum.GetValues<AiProviderKind>().ToList();
    public List<string> Frequencies { get; } = new() { "DAILY", "WEEKLY", "MONTHLY" };
    public string DataFolder => AppPaths.DataDirectory;
    public bool IsPortable => AppPaths.IsPortable;
    public string About => $"{Brand.ProductName} v{Brand.Version}\n{Brand.Owner} – {(Loc.I.Lang == Lang.He ? Brand.TaglineHe : Brand.TaglineEn)}\n{Brand.Website} · {Brand.Phone}\n© {Brand.Owner}. {(Loc.I.Lang == Lang.He ? "כל הזכויות שמורות, בכפוף לרישיונות רכיבי צד שלישי (ראה THIRD-PARTY-NOTICES)." : "All rights reserved, subject to third-party component licenses (see THIRD-PARTY-NOTICES).")}";
    public ObservableCollection<ScheduledScan> Schedules { get; } = new();
    [ObservableProperty] private string _frequency = "WEEKLY";
    [ObservableProperty] private string _time = "19:30";
    [ObservableProperty] private bool _scheduleDeep;
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private bool _hasApiKey;

    public SettingsViewModel(MainViewModel main) => _main = main;

    public bool IsHebrew { get => Loc.I.Lang == Lang.He; set { if (value) _main.SetLanguage(Lang.He); } }
    public bool IsEnglish { get => Loc.I.Lang == Lang.En; set { if (value) _main.SetLanguage(Lang.En); } }
    public bool IsDark { get => S.Theme == ThemeKind.Dark; set { if (value) _main.SetTheme(ThemeKind.Dark); } }
    public bool IsLight { get => S.Theme == ThemeKind.Light; set { if (value) _main.SetTheme(ThemeKind.Light); } }

    public override async void Refresh()
    {
        HasApiKey = S.AiApiKeyProtected is not null;
        OnPropertyChanged(nameof(S)); OnPropertyChanged(nameof(About));
        try
        {
            var list = await TaskSchedulerService.ListAsync(CancellationToken.None);
            Schedules.Clear();
            foreach (var x in list) Schedules.Add(x);
        }
        catch { }
    }

    public void SetApiKey(string key)
    {
        S.AiApiKeyProtected = string.IsNullOrWhiteSpace(key) ? null : App.Services.Secrets.Protect(key.Trim());
        HasApiKey = S.AiApiKeyProtected is not null;
    }

    [RelayCommand]
    private void Save()
    {
        S.SampleSeconds = Math.Clamp(S.SampleSeconds, 3, 30);
        App.Services.SaveSettings();
        Status = Loc.T("settings.saved");
    }

    [RelayCommand]
    private void CreateSchedule()
    {
        PlanWindow.ReviewAndRun(null, new[] { new PlanItem(new ActionRequest("schedule.create", new Dictionary<string, string> { ["frequency"] = Frequency, ["time"] = Time, ["mode"] = ScheduleDeep ? "Deep" : "Quick" })) });
        Refresh();
    }

    [RelayCommand]
    private void DeleteSchedule(ScheduledScan s)
    {
        PlanWindow.ReviewAndRun(null, new[] { new PlanItem(new ActionRequest("schedule.delete", new Dictionary<string, string> { ["frequency"] = s.Name })) });
        Refresh();
    }

    [RelayCommand]
    private void OpenDataFolder() => Process.Start(new ProcessStartInfo("explorer.exe", $"\"{AppPaths.DataDirectory}\"") { UseShellExecute = true });
}
