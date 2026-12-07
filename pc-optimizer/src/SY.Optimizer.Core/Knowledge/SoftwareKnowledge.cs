using System.Text.RegularExpressions;
using SY.Optimizer.Core.Models;

namespace SY.Optimizer.Core.Knowledge;

public static class SoftwareKnowledge
{
    /// <summary>Common preinstalled / promotional apps. A match is a suggestion for review, never an automatic removal.</summary>
    static readonly (Regex Pattern, Bi Note)[] Bloatware =
    {
        (R(@"Candy ?Crush|Bubble ?Witch|Farm ?Heroes|Royal ?Match|Hidden ?City|March of Empires|Disney Magic Kingdoms|Asphalt|Gardenscapes|Homescapes|Township|Solitaire Collection"), new("משחק שהותקן מראש", "Preinstalled game")),
        (R(@"WildTangent|Booking\.com|ExpressVPN.*Trial|Dropbox (Promotion|Offer)|Amazon Assistant|McAfee WebAdvisor|Norton Security Scan|Avast Secure Browser|AVG Secure Browser|Opera Browser Assistant"), new("תוכנה פרסומית/ניסיון שהותקנה מראש", "Promotional/trial preinstalled software")),
        (R(@"^(Microsoft )?(Clipchamp|Bing News|Bing Weather|Microsoft News|Get Help|Microsoft Tips|Feedback Hub|Mixed Reality Portal|3D Viewer|Paint 3D|Skype|Xbox Game Bar Plugin|Microsoft Solitaire)"), new("אפליקציית Windows אופציונלית", "Optional Windows app")),
        (R(@"Driver ?(Booster|Easy|Updater|Support|Genius)|PC ?(Cleaner|Optimizer Pro|Speed ?Up|Accelerate)|Registry ?(Cleaner|Mechanic|Booster)|Advanced SystemCare|Reimage|Restoro|Fortect|SlimCleaner|ByteFence|WinZip Driver|Segurazo|Outbyte"), new("כלי 'אופטימיזציה' או 'עדכון מנהלי התקן' של צד שלישי – לרוב מיותר ולעיתים מטריד", "Third-party 'optimizer' or 'driver updater' – usually unnecessary and sometimes nagging")),
        (R(@"Ask Toolbar|Conduit|Babylon|Delta ?Search|MyWebSearch|Yahoo Toolbar|Search Protect|Web ?Companion|Wave Browser|OneLaunch|Shift Browser"), new("סרגל כלים/דפדפן חשוד (PUP)", "Toolbar/browser often classified as PUP")),
    };

    static readonly (Regex Pattern, string Tool)[] RemoteAccess =
    {
        (R("TeamViewer"), "TeamViewer"), (R("AnyDesk"), "AnyDesk"), (R("RustDesk"), "RustDesk"), (R("Chrome Remote Desktop"), "Chrome Remote Desktop"),
        (R("UltraVNC|TightVNC|RealVNC|VNC (Server|Viewer)|TigerVNC"), "VNC"), (R("Splashtop"), "Splashtop"), (R("ScreenConnect|ConnectWise Control"), "ConnectWise ScreenConnect"),
        (R("LogMeIn|GoTo ?Resolve|GoToAssist"), "LogMeIn / GoTo"), (R("Atera"), "Atera"), (R("Radmin"), "Radmin"), (R("Ammyy"), "Ammyy Admin"), (R("Supremo"), "Supremo"),
        (R("AeroAdmin"), "AeroAdmin"), (R("Zoho Assist"), "Zoho Assist"), (R("NinjaRMM|NinjaOne"), "NinjaOne"), (R("Kaseya"), "Kaseya"), (R("Parsec"), "Parsec"), (R("DWService|DWAgent"), "DWService"),
        (R("Remote Utilities"), "Remote Utilities"), (R("BeyondTrust|Bomgar"), "BeyondTrust"), (R("MeshAgent|MeshCentral"), "MeshCentral"), (R("Action1"), "Action1"), (R("SimpleHelp"), "SimpleHelp"),
    };

    static readonly Dictionary<string, string> RemoteProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        ["TeamViewer"] = "TeamViewer", ["TeamViewer_Service"] = "TeamViewer", ["AnyDesk"] = "AnyDesk", ["rustdesk"] = "RustDesk", ["remoting_host"] = "Chrome Remote Desktop",
        ["winvnc"] = "VNC", ["tvnserver"] = "VNC", ["vncserver"] = "VNC", ["SRService"] = "Splashtop", ["SplashtopRemote"] = "Splashtop", ["ScreenConnect.ClientService"] = "ConnectWise ScreenConnect",
        ["LMIGuardianSvc"] = "LogMeIn / GoTo", ["AteraAgent"] = "Atera", ["rserver3"] = "Radmin", ["AA_v3"] = "Ammyy Admin", ["Supremo"] = "Supremo", ["AeroAdmin"] = "AeroAdmin",
        ["NinjaRMMAgent"] = "NinjaOne", ["AgentMon"] = "Kaseya", ["parsecd"] = "Parsec", ["dwagent"] = "DWService", ["rutserv"] = "Remote Utilities", ["MeshAgent"] = "MeshCentral",
    };

    /// <summary>Products where several installed versions is expected (runtimes) and must not be flagged as duplicates.</summary>
    static readonly Regex SideBySideOk = R(@"Visual C\+\+|\.NET|Windows SDK|Windows Driver Kit|DirectX|Runtime|Redistributable|Update for|Hotfix|Language Pack|SDK|Python Launcher|WebView2|Edge Update|Driver|Intel\(R\)|AMD|NVIDIA|Realtek|Microsoft Visual Studio|Java\(TM\) SE Development Kit|Office 16 Click-to-Run|Microsoft 365 Apps|Teams Machine-Wide");

    static readonly Regex AntivirusNames = R(@"McAfee|Norton|Avast|AVG|Kaspersky|Bitdefender|ESET|Avira|Sophos|Trend Micro|Panda|Malwarebytes|Webroot|F-Secure|G Data|Comodo|360 Total Security|Total ?AV|TotalAV|Zone ?Alarm|Check Point|Symantec Endpoint|Cylance|SentinelOne|CrowdStrike");

    static Regex R(string p) => new(p, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static Bi? BloatwareNote(string name)
    {
        foreach (var (p, note) in Bloatware) if (p.IsMatch(name)) return note;
        return null;
    }

    public static string? RemoteToolFromName(string name)
    {
        foreach (var (p, tool) in RemoteAccess) if (p.IsMatch(name)) return tool;
        return null;
    }

    public static string? RemoteToolFromProcess(string processName) => RemoteProcesses.GetValueOrDefault(processName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? processName[..^4] : processName);

    public static bool AllowsSideBySide(string name) => SideBySideOk.IsMatch(name);

    public static bool IsAntivirusProduct(string name) => AntivirusNames.IsMatch(name);

    /// <summary>Normalizes a program name for duplicate detection: strips versions, years, architecture tags.</summary>
    public static string NormalizeName(string name)
    {
        var n = Regex.Replace(name, @"\(.*?\)|\[.*?\]", " ");
        n = Regex.Replace(n, @"\bv?\d+(\.\d+)*\b|\b(x64|x86|64-bit|32-bit|amd64|arm64)\b", " ", RegexOptions.IgnoreCase);
        n = Regex.Replace(n, @"\s+", " ").Trim().ToLowerInvariant();
        return n;
    }
}
