namespace SY.Optimizer.Data;

/// <summary>
/// Resolves where data is stored. Portable mode (a "portable.txt" file next to the EXE, or running from a removable drive)
/// keeps everything next to the program so a technician's USB stick carries its own history.
/// </summary>
public static class AppPaths
{
    static string? _override;

    public static void Override(string dataDirectory) => _override = dataDirectory;

    public static bool IsPortable
    {
        get
        {
            var baseDir = AppContext.BaseDirectory;
            if (File.Exists(Path.Combine(baseDir, "portable.txt"))) return true;
            if (File.Exists(Path.Combine(baseDir, "installed.txt"))) return false;
            try
            {
                var root = Path.GetPathRoot(baseDir);
                return root is not null && OperatingSystem.IsWindows() && new DriveInfo(root).DriveType == DriveType.Removable;
            }
            catch { return false; }
        }
    }

    public static string DataDirectory
    {
        get
        {
            var dir = _override ?? (IsPortable
                ? Path.Combine(AppContext.BaseDirectory, "SYOptimizerData")
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SYOptimizer"));
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    public static string DatabasePath => Path.Combine(DataDirectory, "history.db");
    public static string ReportsDirectory { get { var d = Path.Combine(DataDirectory, "Reports"); Directory.CreateDirectory(d); return d; } }
    public static string LogsDirectory { get { var d = Path.Combine(DataDirectory, "Logs"); Directory.CreateDirectory(d); return d; } }
    public static string CrashMarkerPath => Path.Combine(DataDirectory, "session.lock");
}
