using System.Windows;
using System.Windows.Threading;
using SY.Optimizer.App.Infrastructure;
using SY.Optimizer.Core.Models;
using SY.Optimizer.Data;
using SY.Optimizer.Windows.Infrastructure;

namespace SY.Optimizer.App;

public partial class App : Application
{
    public string[] StartupArgs { get; init; } = Array.Empty<string>();
    public static AppServices Services { get; private set; } = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var smokeIdx = Array.IndexOf(StartupArgs, "--ui-smoke");
        if (smokeIdx >= 0)
        {
            // Isolated data folder so smoke tests never touch real history/settings.
            AppPaths.Override(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "SYOptimizerSmoke-" + Guid.NewGuid().ToString("N")));
        }
        Log.Directory = AppPaths.LogsDirectory;
        DispatcherUnhandledException += OnUiException;
        AppDomain.CurrentDomain.UnhandledException += (_, ev) => Log.Error("Unhandled", ev.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, ev) => { Log.Error("Unobserved task", ev.Exception); ev.SetObserved(); };

        var crashed = System.IO.File.Exists(AppPaths.CrashMarkerPath);
        try { System.IO.File.WriteAllText(AppPaths.CrashMarkerPath, Environment.ProcessId.ToString()); } catch { }

        Services = new AppServices();
        Loc.I.Lang = Services.Settings.Language;
        ApplyTheme(Services.Settings.Theme);
        if (crashed && smokeIdx < 0) Services.Notify(Severity.Medium, new Bi("התוכנה לא נסגרה כראוי בפעם הקודמת. אם בוצעו פעולות – בדוק את מרכז השחזור.", "The program did not close properly last time. If actions were running – check the restore center."));

        var window = new MainWindow();
        MainWindow = window;
        if (smokeIdx >= 0)
        {
            var outDir = smokeIdx + 1 < StartupArgs.Length && !StartupArgs[smokeIdx + 1].StartsWith("--") ? StartupArgs[smokeIdx + 1] : System.IO.Path.GetTempPath();
            _ = SmokeTest.RunAsync(window, outDir, StartupArgs.Contains("--with-scan"));
        }
        else window.Show();
    }

    public static void ApplyTheme(Data.ThemeKind theme)
    {
        var dicts = Current.Resources.MergedDictionaries;
        dicts[0] = new ResourceDictionary { Source = new Uri(theme == Data.ThemeKind.Light ? "Themes/Light.xaml" : "Themes/Dark.xaml", UriKind.Relative) };
    }

    void OnUiException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("UI exception", e.Exception);
        if (SmokeTest.Active) { SmokeTest.Fail(e.Exception); e.Handled = true; return; }
        MessageBox.Show($"{Loc.T("common.error")}: {e.Exception.Message}", Loc.T("app.title"), MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { Services?.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(3)); } catch { }
        try { System.IO.File.Delete(AppPaths.CrashMarkerPath); } catch { }
        base.OnExit(e);
    }
}
