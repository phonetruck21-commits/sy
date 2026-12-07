using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SY.Optimizer.Core.Models;
using SY.Optimizer.Data;
using SY.Optimizer.Windows;

namespace SY.Optimizer.App.Infrastructure;

/// <summary>
/// UI smoke test for CI on a real Windows runner: <c>SYOptimizer.exe --ui-smoke &lt;outDir&gt; [--with-scan]</c>.
/// Uses an isolated temp data folder, optionally runs one read-only Quick scan (never applies fixes),
/// then renders every page in Hebrew/English × dark/light to PNG and exits with 0 (ok) or 1 (a binding/render exception occurred).
/// </summary>
public static class SmokeTest
{
    public static bool Active { get; private set; }
    static readonly List<string> Errors = new();

    public static void Fail(Exception ex) { lock (Errors) Errors.Add(ex.ToString()); }

    public static async Task RunAsync(MainWindow window, string outDir, bool withScan)
    {
        Active = true;
        var code = 0;
        // WPF binding failures are silent at runtime; capture them so a typo in a binding path fails the smoke test.
        PresentationTraceSources.Refresh();
        PresentationTraceSources.DataBindingSource.Listeners.Add(new BindingErrorListener());
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        // Canary: one deliberately broken binding proves the listener works; otherwise "0 binding errors" would mean nothing.
        var canary = new System.Windows.Controls.TextBlock { DataContext = new object() };
        canary.SetBinding(System.Windows.Controls.TextBlock.TextProperty, new System.Windows.Data.Binding("SmokeCanaryMissingProperty"));
        lock (Errors)
        {
            var caught = Errors.RemoveAll(e => e.Contains("SmokeCanaryMissingProperty"));
            if (caught == 0) Errors.Add("Binding-error detection is not active (canary binding error was not reported).");
        }
        try
        {
            Directory.CreateDirectory(outDir);
            window.Width = 1440; window.Height = 900;
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = 0; window.Top = 0;
            window.ShowActivated = false;
            window.Show();
            await Idle();

            if (withScan)
            {
                var outcome = await Task.Run(() => App.Services.Scanner.ScanAsync(new ScanOptions(ScanMode.Quick, 3, null, false), null, CancellationToken.None));
                App.Services.CompleteScan(outcome);
                File.WriteAllText(Path.Combine(outDir, "scan-summary.txt"),
                    $"score={outcome.Result.Score.Overall}\nfindings={outcome.Result.Findings.Count}\ngaps={outcome.Snapshot.Gaps.Count}\n");
            }

            var vm = window.Vm;
            foreach (var lang in new[] { Lang.He, Lang.En })
            foreach (var theme in new[] { ThemeKind.Dark, ThemeKind.Light })
            {
                vm.SetLanguage(lang); vm.SetTheme(theme);
                foreach (var key in vm.Nav.Select(n => n.Key).ToList())
                {
                    vm.Navigate(key);
                    await Idle();
                    Render(window, Path.Combine(outDir, $"{lang}-{theme}-{key.Replace("nav.", "")}.png".ToLowerInvariant()));
                }
            }
        }
        catch (Exception ex) { Fail(ex); }
        lock (Errors)
        {
            if (Errors.Count > 0) { code = 1; File.WriteAllText(Path.Combine(outDir, "errors.txt"), string.Join("\n\n", Errors)); }
        }
        File.WriteAllText(Path.Combine(outDir, "result.txt"), code == 0 ? "PASS" : "FAIL");
        Application.Current.Shutdown(code);
    }

    sealed class BindingErrorListener : TraceListener
    {
        readonly System.Text.StringBuilder _line = new();
        public override void Write(string? message) => _line.Append(message);
        public override void WriteLine(string? message)
        {
            _line.Append(message);
            var text = _line.ToString(); _line.Clear();
            lock (Errors) Errors.Add("Binding: " + text);
        }
    }

    static async Task Idle()
    {
        await Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        await Task.Delay(400);
        await Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
    }

    static void Render(Window w, string path)
    {
        if (w.Content is not FrameworkElement root) return;
        var dpi = VisualTreeHelper.GetDpi(w);
        var width = (int)Math.Max(1, root.ActualWidth * dpi.DpiScaleX);
        var height = (int)Math.Max(1, root.ActualHeight * dpi.DpiScaleY);
        var bmp = new RenderTargetBitmap(width, height, dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle((Brush)Application.Current.Resources["Bg"], null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
            dc.DrawRectangle(new VisualBrush(root), null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
        }
        bmp.Render(dv);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(path);
        enc.Save(fs);
    }
}
