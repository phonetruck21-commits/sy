using System.Security.Principal;
using Microsoft.Win32;

namespace SY.Optimizer.Windows.Infrastructure;

public static class Env
{
    public static bool IsElevated
    {
        get
        {
            using var id = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
        }
    }

    public static string WindowsDir => Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    public static string SystemDrive => Path.GetPathRoot(WindowsDir) ?? @"C:\";
    public static string LocalAppData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    public static string RoamingAppData => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    public static string UserProfile => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    public static string ProgramData => Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);

    public static object? Reg(RegistryKey root, string path, string name)
    {
        try { using var k = root.OpenSubKey(path); return k?.GetValue(name); } catch { return null; }
    }

    public static bool RegKeyExists(RegistryKey root, string path)
    {
        try { using var k = root.OpenSubKey(path); return k is not null; } catch { return false; }
    }

    /// <summary>Extracts the executable path from a command line such as "C:\x\a.exe" -arg or C:\x\a.exe /s.</summary>
    public static string? ExtractExecutable(string? command)
    {
        if (string.IsNullOrWhiteSpace(command)) return null;
        var c = Environment.ExpandEnvironmentVariables(command.Trim());
        if (c.StartsWith('"'))
        {
            var end = c.IndexOf('"', 1);
            return end > 1 ? c[1..end] : null;
        }
        var idx = c.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (idx > 0) return c[..(idx + 4)];
        var space = c.IndexOf(' ');
        return space > 0 ? c[..space] : c;
    }
}
