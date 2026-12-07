using SY.Optimizer.Core.Models;
using SY.Optimizer.Core.Snapshot;
using SY.Optimizer.Windows.Infrastructure;

namespace SY.Optimizer.Windows.Collectors;

/// <summary>
/// Single source of truth for what each cleanup category contains. The scanner previews exactly these files and
/// the executor re-enumerates them with the same rules at execution time. Browser categories touch cache folders only –
/// never cookies, saved passwords, history or profiles.
/// </summary>
public static class CleanupDefinitions
{
    public sealed record Definition(CleanupKind Kind, Bi Title, Bi Description, bool IsPersonal, bool RequiresAdmin, bool SafeByDefault, Reversibility Reversibility, Func<IEnumerable<string>> Roots, Func<FileInfo, bool> Filter, bool Recurse = true);

    static readonly DateTime Now = DateTime.UtcNow;
    static bool OlderThan(FileInfo f, TimeSpan age) => DateTime.UtcNow - f.LastWriteTimeUtc > age;

    static IEnumerable<string> BrowserCacheRoots()
    {
        var local = Env.LocalAppData;
        var chromium = new[]
        {
            Path.Combine(local, @"Google\Chrome\User Data"), Path.Combine(local, @"Microsoft\Edge\User Data"),
            Path.Combine(local, @"BraveSoftware\Brave-Browser\User Data"), Path.Combine(local, @"Vivaldi\User Data"),
        };
        foreach (var root in chromium.Where(Directory.Exists))
        {
            IEnumerable<string> profiles;
            try { profiles = Directory.EnumerateDirectories(root).Where(d => Path.GetFileName(d) is "Default" or "System Profile" || Path.GetFileName(d).StartsWith("Profile ", StringComparison.Ordinal)).ToList(); }
            catch { continue; }
            foreach (var p in profiles)
                foreach (var sub in new[] { "Cache", "Code Cache", "GPUCache", @"Service Worker\CacheStorage", @"Service Worker\ScriptCache" })
                    yield return Path.Combine(p, sub);
            yield return Path.Combine(root, "ShaderCache");
            yield return Path.Combine(root, "GrShaderCache");
        }
        var ff = Path.Combine(local, @"Mozilla\Firefox\Profiles");
        if (Directory.Exists(ff))
        {
            List<string> profiles;
            try { profiles = Directory.EnumerateDirectories(ff).ToList(); } catch { profiles = new(); }
            foreach (var p in profiles) { yield return Path.Combine(p, "cache2"); yield return Path.Combine(p, "startupCache"); }
        }
    }

    public static readonly IReadOnlyList<Definition> All = new List<Definition>
    {
        new(CleanupKind.UserTemp, new("קבצים זמניים של המשתמש", "User temporary files"), new("קבצים בתיקיית TEMP שלא שונו ב-24 השעות האחרונות. תוכנות יוצרות אותם מחדש לפי הצורך.", "Files in the TEMP folder not modified in the last 24 hours. Programs recreate them as needed."),
            false, false, true, Reversibility.Irreversible, () => new[] { Path.GetTempPath() }, f => OlderThan(f, TimeSpan.FromHours(24))),
        new(CleanupKind.WindowsTemp, new("קבצים זמניים של Windows", "Windows temporary files"), new("קבצים ב-Windows\\Temp שלא שונו ב-24 השעות האחרונות.", "Files in Windows\\Temp not modified in the last 24 hours."),
            false, true, true, Reversibility.Irreversible, () => new[] { Path.Combine(Env.WindowsDir, "Temp") }, f => OlderThan(f, TimeSpan.FromHours(24))),
        new(CleanupKind.BrowserCache, new("מטמון דפדפנים", "Browser caches"), new("מטמון של Chrome, Edge, Brave, Vivaldi ו-Firefox בלבד. סיסמאות, עוגיות התחברות, היסטוריה ומועדפים אינם נגעים. מומלץ לסגור את הדפדפנים לפני; קבצים נעולים ידולגו.", "Cache only for Chrome, Edge, Brave, Vivaldi and Firefox. Passwords, login cookies, history and bookmarks are not touched. Close browsers first; locked files are skipped."),
            false, false, true, Reversibility.Irreversible, BrowserCacheRoots, _ => true),
        new(CleanupKind.AppCache, new("מטמון אפליקציות ומערכת גרפית", "App and graphics caches"), new("מטמון אינטרנט של Windows, מטמון Shaders של DirectX/NVIDIA/AMD ומטמון Teams (גרסה קלאסית). נבנה מחדש אוטומטית.", "Windows internet cache, DirectX/NVIDIA/AMD shader caches and classic Teams cache. Rebuilt automatically."),
            false, false, true, Reversibility.Irreversible, () => new[]
            {
                Path.Combine(Env.LocalAppData, @"Microsoft\Windows\INetCache"), Path.Combine(Env.LocalAppData, "D3DSCache"), Path.Combine(Env.LocalAppData, @"NVIDIA\DXCache"),
                Path.Combine(Env.LocalAppData, @"NVIDIA\GLCache"), Path.Combine(Env.LocalAppData, @"AMD\DxCache"), Path.Combine(Env.LocalAppData, @"AMD\DxcCache"),
                Path.Combine(Env.RoamingAppData, @"Microsoft\Teams\Cache"), Path.Combine(Env.RoamingAppData, @"Microsoft\Teams\Service Worker\CacheStorage"), Path.Combine(Env.RoamingAppData, @"Microsoft\Teams\GPUCache"),
            }, _ => true),
        new(CleanupKind.CrashDumps, new("קובצי קריסה (Crash Dumps)", "Crash dump files"), new("קובצי Dump של תוכנות וממסכים כחולים. שימושיים לאבחון – במצב טכנאי מומלץ לנתח לפני מחיקה.", "Dump files from crashed apps and blue screens. Useful for diagnosis – in technician mode analyse before deleting."),
            false, false, false, Reversibility.Irreversible, () => new[] { Path.Combine(Env.LocalAppData, "CrashDumps"), Path.Combine(Env.WindowsDir, "Minidump"), Path.Combine(Env.WindowsDir, "LiveKernelReports") },
            f => f.Extension.Equals(".dmp", StringComparison.OrdinalIgnoreCase)),
        new(CleanupKind.WindowsErrorReports, new("דוחות שגיאה של Windows", "Windows error reports"), new("דוחות קריסה שכבר נשלחו או ממתינים בתור (WER).", "Crash reports already sent or queued (WER)."),
            false, false, true, Reversibility.Irreversible, () => new[]
            {
                Path.Combine(Env.ProgramData, @"Microsoft\Windows\WER\ReportArchive"), Path.Combine(Env.ProgramData, @"Microsoft\Windows\WER\ReportQueue"),
                Path.Combine(Env.LocalAppData, @"Microsoft\Windows\WER\ReportArchive"), Path.Combine(Env.LocalAppData, @"Microsoft\Windows\WER\ReportQueue"),
            }, _ => true),
        new(CleanupKind.DeliveryOptimization, new("מטמון Delivery Optimization", "Delivery Optimization cache"), new("עותקי עדכונים ששימשו לשיתוף עם מחשבים אחרים. נמחק באמצעות הפקודה הרשמית של Windows.", "Update copies used for peer sharing. Removed via the official Windows cmdlet."),
            false, true, true, Reversibility.Irreversible, () => new[] { Path.Combine(Env.WindowsDir, @"ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache") }, _ => true),
        new(CleanupKind.ThumbnailCache, new("מטמון תמונות ממוזערות", "Thumbnail cache"), new("תמונות ממוזערות של סייר הקבצים. נבנות מחדש בגלישה בתיקיות.", "File Explorer thumbnails. Rebuilt when browsing folders."),
            false, false, false, Reversibility.Irreversible, () => new[] { Path.Combine(Env.LocalAppData, @"Microsoft\Windows\Explorer") },
            f => f.Name.StartsWith("thumbcache_", StringComparison.OrdinalIgnoreCase) || f.Name.StartsWith("iconcache_", StringComparison.OrdinalIgnoreCase), Recurse: false),
        new(CleanupKind.WindowsUpdateCache, new("קובצי הורדה של Windows Update", "Windows Update download cache"), new("קובצי התקנה של עדכונים שכבר הותקנו. מחייב עצירה זמנית של שירות Windows Update.", "Installer files of updates already installed. Requires temporarily stopping the Windows Update service."),
            false, true, false, Reversibility.Irreversible, () => new[] { Path.Combine(Env.WindowsDir, @"SoftwareDistribution\Download") }, _ => true),
        new(CleanupKind.OldDownloads, new("הורדות ישנות (מעל 90 יום)", "Old downloads (90+ days)"), new("קבצים אישיים בתיקיית ההורדות שלא שונו 90 יום. שום קובץ לא נבחר מראש – בחר ידנית. יועברו לסל המיחזור.", "Personal files in Downloads untouched for 90 days. Nothing is pre-selected – choose manually. They go to the Recycle Bin."),
            true, false, false, Reversibility.Reversible, () => new[] { DownloadsFolder() }, f => OlderThan(f, TimeSpan.FromDays(90)) && !IsInstaller(f)),
        new(CleanupKind.OldInstallers, new("קובצי התקנה ישנים", "Old installer files"), new("קובצי EXE/MSI/MSIX בהורדות שלא שונו 30 יום. יועברו לסל המיחזור לאחר בחירה ידנית.", "EXE/MSI/MSIX files in Downloads untouched for 30 days. Moved to the Recycle Bin after manual selection."),
            true, false, false, Reversibility.Reversible, () => new[] { DownloadsFolder() }, f => IsInstaller(f) && OlderThan(f, TimeSpan.FromDays(30))),
    };

    public static Definition Get(CleanupKind kind) => All.First(d => d.Kind == kind);

    static bool IsInstaller(FileInfo f) => f.Extension.ToLowerInvariant() is ".exe" or ".msi" or ".msix" or ".msixbundle" or ".appx" or ".appxbundle";

    public static string DownloadsFolder()
    {
        try
        {
            var v = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders", "{374DE290-123F-4565-9164-39C4925E467B}", null) as string;
            if (!string.IsNullOrWhiteSpace(v)) return Environment.ExpandEnvironmentVariables(v);
        }
        catch { }
        return Path.Combine(Env.UserProfile, "Downloads");
    }
}
