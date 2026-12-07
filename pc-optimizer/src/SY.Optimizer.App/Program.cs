using SY.Optimizer.Windows.Execution;

namespace SY.Optimizer.App;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // Elevated worker mode: no UI, serves approved admin actions to the parent process over a verified pipe.
        if (args.Length > 0 && args[0] == "--elevated-worker")
        {
            SY.Optimizer.Windows.Infrastructure.Log.Directory = SY.Optimizer.Data.AppPaths.LogsDirectory;
            return ElevatedWorker.RunAsync(args).GetAwaiter().GetResult();
        }
        var app = new App { StartupArgs = args };
        app.InitializeComponent();
        return app.Run();
    }
}
