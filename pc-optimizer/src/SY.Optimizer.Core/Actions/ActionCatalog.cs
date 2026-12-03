using System.Text.RegularExpressions;
using SY.Optimizer.Core.Models;

namespace SY.Optimizer.Core.Actions;

public enum ParamKind { Enum, Regex, AbsolutePath, PathList, IntRange, Time }

public sealed record ParamSpec(string Name, ParamKind Kind, bool Required = true, string[]? Allowed = null, string? Pattern = null, int Min = 0, int Max = 0);

/// <summary>Definition of an allow-listed operation. Executors exist only for ids defined here.</summary>
public sealed record ActionDefinition
{
    public required string Id { get; init; }
    public required ModuleKind Module { get; init; }
    public required Bi Title { get; init; }
    public required Bi Purpose { get; init; }
    public required Bi Consequences { get; init; }
    /// <summary>Human-readable command shown to the user before approval. {param} placeholders are filled in.</summary>
    public required string CommandDisplay { get; init; }
    public bool RequiresAdmin { get; init; }
    public Reversibility Reversibility { get; init; }
    public RebootNeed Reboot { get; init; } = RebootNeed.No;
    /// <summary>Significant changes trigger a restore point first (when supported).</summary>
    public bool Significant { get; init; }
    /// <summary>Changes system state (false = read-only diagnostic/scan).</summary>
    public bool ChangesSystem { get; init; } = true;
    /// <summary>Available only in technician PRO mode.</summary>
    public bool ProOnly { get; init; }
    public TimeSpan Timeout { get; init; } = TimeSpan.FromMinutes(2);
    public IReadOnlyList<ParamSpec> Parameters { get; init; } = Array.Empty<ParamSpec>();

    public string RenderCommand(IReadOnlyDictionary<string, string> p)
    {
        var s = CommandDisplay;
        foreach (var kv in p) s = s.Replace("{" + kv.Key + "}", kv.Value, StringComparison.Ordinal);
        return s;
    }
}

public sealed record ValidationResult(bool Ok, string? Error)
{
    public static readonly ValidationResult Success = new(true, null);
    public static ValidationResult Fail(string e) => new(false, e);
}

/// <summary>
/// The single allow-list of operations the product may perform. Anything not listed here cannot run,
/// regardless of whether the request comes from the UI, a schedule or an AI suggestion.
/// </summary>
public static class ActionCatalog
{
    // Security-relevant services that must never be disabled to "improve performance".
    public static readonly HashSet<string> ProtectedServices = new(StringComparer.OrdinalIgnoreCase)
    {
        "WinDefend", "WdNisSvc", "WdNisDrv", "WdFilter", "WdBoot", "Sense", "SecurityHealthService", "wscsvc", "mpssvc", "BFE",
        "EventLog", "RpcSs", "RpcEptMapper", "DcomLaunch", "LSM", "SamSs", "CryptSvc", "Winmgmt", "wuauserv", "TrustedInstaller",
        "WaaSMedicSvc", "BITS", "Dhcp", "Dnscache", "nsi", "Power", "PlugPlay", "ProfSvc", "Schedule", "SENS", "UserManager",
        "VaultSvc", "KeyIso", "gpsvc", "AppIDSvc", "EFS", "BDESVC", "TPM", "TrkWks", "Audiosrv", "AudioEndpointBuilder",
        "CoreMessagingRegistrar", "BrokerInfrastructure", "SystemEventsBroker", "TimeBrokerSvc", "StateRepository", "msiserver",
        "VSS", "swprv", "SDRSVC", "fhsvc", "wbengine", "WinHttpAutoProxySvc", "NlaSvc", "netprofm", "LanmanWorkstation", "W32Time",
        "WlanSvc", "Netman", "iphlpsvc", "mpsdrv", "SgrmBroker", "webthreatdefsvc", "webthreatdefusersvc"
    };

    static readonly string[] StartupSources = Enum.GetNames<Snapshot.StartupSource>().Where(n => n != nameof(Snapshot.StartupSource.Service)).ToArray();
    static readonly string[] CleanupKinds = Enum.GetNames<Snapshot.CleanupKind>();
    const string DriveLetter = "^[A-Za-z]$";
    const string ServiceName = @"^[A-Za-z0-9_.\-@$ ]{1,256}$";
    const string TaskPath = @"^\\[^<>|""\r\n]{1,512}$";
    const string RegistryKeyId = @"^(HKLM64|HKLM32|HKCU)\\[^\r\n\\]{1,260}$";
    const string AppxName = @"^[A-Za-z0-9._\-~]{3,256}$";

    public static readonly IReadOnlyList<ActionDefinition> All = new List<ActionDefinition>
    {
        // ---------- Startup ----------
        new()
        {
            Id = "startup.disable", Module = ModuleKind.Startup,
            Title = new("השבתת פריט הפעלה", "Disable startup item"),
            Purpose = new("מונע מהתוכנה לעלות אוטומטית עם Windows, באותו מנגנון של מנהל המשימות.", "Stops the program from starting with Windows, using the same mechanism as Task Manager."),
            Consequences = new("התוכנה לא תיפתח אוטומטית. ניתן להפעיל ידנית או לבטל את השינוי ממרכז השחזור.", "The program will not open automatically. You can still run it manually or undo from the restore center."),
            CommandDisplay = "Startup item '{name}' ({source}) → Disabled (StartupApproved / Disable-ScheduledTask)",
            Reversibility = Reversibility.Reversible,
            Parameters = new[] { new ParamSpec("source", ParamKind.Enum, Allowed: StartupSources), new ParamSpec("name", ParamKind.Regex, Pattern: @"^[^\r\n\x00]{1,260}$"), new ParamSpec("location", ParamKind.Regex, Pattern: @"^[^\r\n\x00]{1,1024}$") },
        },
        new()
        {
            Id = "startup.enable", Module = ModuleKind.Startup,
            Title = new("הפעלה מחדש של פריט הפעלה", "Re-enable startup item"),
            Purpose = new("מחזיר פריט הפעלה שהושבת.", "Restores a previously disabled startup item."),
            Consequences = new("התוכנה תעלה שוב עם Windows.", "The program will start with Windows again."),
            CommandDisplay = "Startup item '{name}' ({source}) → Enabled",
            Reversibility = Reversibility.Reversible,
            Parameters = new[] { new ParamSpec("source", ParamKind.Enum, Allowed: StartupSources), new ParamSpec("name", ParamKind.Regex, Pattern: @"^[^\r\n\x00]{1,260}$"), new ParamSpec("location", ParamKind.Regex, Pattern: @"^[^\r\n\x00]{1,1024}$") },
        },
        new()
        {
            Id = "service.setStartType", Module = ModuleKind.Startup,
            Title = new("שינוי סוג הפעלה של שירות", "Change service start type"),
            Purpose = new("מעביר שירות צד שלישי שאינו חיוני להפעלה ידנית או מושהית כדי לקצר את האתחול.", "Moves a non-essential third-party service to manual or delayed start to shorten boot."),
            Consequences = new("השירות יופעל רק כשיידרש. שירותי אבטחה ומערכת חסומים לשינוי.", "The service starts only on demand. Security and core system services are blocked from changes."),
            CommandDisplay = "Set-Service -Name '{name}' -StartupType {startType}",
            RequiresAdmin = true, Reversibility = Reversibility.Reversible, Significant = true,
            Parameters = new[] { new ParamSpec("name", ParamKind.Regex, Pattern: ServiceName), new ParamSpec("startType", ParamKind.Enum, Allowed: new[] { "Automatic", "AutomaticDelayed", "Manual", "Disabled" }) },
        },

        // ---------- Storage ----------
        new()
        {
            Id = "cleanup.category", Module = ModuleKind.Storage,
            Title = new("ניקוי קטגוריית קבצים", "Clean file category"),
            Purpose = new("מוחק קבצים זמניים/מטמון שהוצגו ברשימה לפני הביצוע.", "Deletes temporary/cache files that were listed before execution."),
            Consequences = new("קבצים זמניים נמחקים לצמיתות; קבצים אישיים מועברים לסל המיחזור. קבצים נעולים מדולגים.", "Temporary files are deleted permanently; personal files go to the Recycle Bin. Locked files are skipped."),
            CommandDisplay = "Remove files in category {kind} (only files listed in the scan)",
            Reversibility = Reversibility.Irreversible, Timeout = TimeSpan.FromMinutes(20),
            Parameters = new[] { new ParamSpec("kind", ParamKind.Enum, Allowed: CleanupKinds) },
        },
        new()
        {
            Id = "files.recycle", Module = ModuleKind.Storage,
            Title = new("העברת קבצים נבחרים לסל המיחזור", "Move selected files to the Recycle Bin"),
            Purpose = new("מפנה מקום מקבצים שבחרת בעצמך (כפולים, גדולים או הורדות ישנות).", "Frees space from files you selected (duplicates, large files or old downloads)."),
            Consequences = new("הקבצים עוברים לסל המיחזור וניתן לשחזר אותם משם עד לריקונו.", "Files go to the Recycle Bin and can be restored from there until it is emptied."),
            CommandDisplay = "Send {count} selected file(s) to the Recycle Bin",
            Reversibility = Reversibility.Reversible, Timeout = TimeSpan.FromMinutes(20),
            Parameters = new[] { new ParamSpec("paths", ParamKind.PathList) },
        },
        new()
        {
            Id = "recyclebin.empty", Module = ModuleKind.Storage,
            Title = new("ריקון סל המיחזור", "Empty the Recycle Bin"),
            Purpose = new("מוחק לצמיתות את תוכן סל המיחזור.", "Permanently deletes the Recycle Bin contents."),
            Consequences = new("לא ניתן לשחזר את הקבצים לאחר הריקון.", "Files cannot be recovered after emptying."),
            CommandDisplay = "SHEmptyRecycleBin(all drives)",
            Reversibility = Reversibility.Irreversible,
        },

        // ---------- Software ----------
        new()
        {
            Id = "software.uninstall", Module = ModuleKind.Software,
            Title = new("הסרת תוכנה (מסיר רשמי)", "Uninstall program (official uninstaller)"),
            Purpose = new("מפעיל את מנגנון ההסרה הרשמי שהתוכנה רשמה ב-Windows.", "Runs the official uninstaller the program registered with Windows."),
            Consequences = new("התוכנה והגדרותיה יוסרו. ייתכן שהמסיר יציג חלונות משלו. לא ניתן לבטל — יש להתקין מחדש.", "The program and its settings are removed. The uninstaller may show its own windows. Cannot be undone — reinstall required."),
            CommandDisplay = "Official uninstaller registered at {key}",
            Reversibility = Reversibility.Irreversible, Reboot = RebootNeed.Maybe, Significant = true, Timeout = TimeSpan.FromMinutes(30),
            Parameters = new[] { new ParamSpec("key", ParamKind.Regex, Pattern: RegistryKeyId) },
        },
        new()
        {
            Id = "software.uninstallStoreApp", Module = ModuleKind.Software,
            Title = new("הסרת אפליקציית Store למשתמש הנוכחי", "Remove Store app for current user"),
            Purpose = new("מסיר אפליקציה מותקנת מראש (Bloatware) עבור המשתמש הנוכחי בלבד.", "Removes a preinstalled app (bloatware) for the current user only."),
            Consequences = new("ניתן להתקין מחדש מ-Microsoft Store.", "Can be reinstalled from the Microsoft Store."),
            CommandDisplay = "Remove-AppxPackage -Package '{package}'",
            Reversibility = Reversibility.PartiallyReversible,
            Parameters = new[] { new ParamSpec("package", ParamKind.Regex, Pattern: AppxName) },
        },

        // ---------- Security ----------
        new()
        {
            Id = "defender.quickScan", Module = ModuleKind.Security,
            Title = new("סריקה מהירה ב-Microsoft Defender", "Microsoft Defender quick scan"),
            Purpose = new("מריץ סריקה מהירה באמצעות מנוע Defender המובנה.", "Runs a quick scan with the built-in Defender engine."),
            Consequences = new("עשוי להאט את המחשב בזמן הסריקה. איומים מטופלים לפי מדיניות Defender.", "May slow the PC during the scan. Threats are handled per Defender policy."),
            CommandDisplay = "\"%ProgramFiles%\\Windows Defender\\MpCmdRun.exe\" -Scan -ScanType 1",
            Reversibility = Reversibility.NotApplicable, ChangesSystem = false, Timeout = TimeSpan.FromMinutes(60),
        },
        new()
        {
            Id = "defender.fullScan", Module = ModuleKind.Security,
            Title = new("סריקה מלאה ב-Microsoft Defender", "Microsoft Defender full scan"),
            Purpose = new("סריקה מקיפה של כל הקבצים. עשויה להימשך שעות.", "Comprehensive scan of all files. May take hours."),
            Consequences = new("עומס דיסק ומעבד ממושך.", "Prolonged disk and CPU load."),
            CommandDisplay = "\"%ProgramFiles%\\Windows Defender\\MpCmdRun.exe\" -Scan -ScanType 2",
            Reversibility = Reversibility.NotApplicable, ChangesSystem = false, Timeout = TimeSpan.FromHours(6),
        },
        new()
        {
            Id = "defender.updateSignatures", Module = ModuleKind.Security,
            Title = new("עדכון חתימות Defender", "Update Defender signatures"),
            Purpose = new("מוריד את הגדרות הווירוסים העדכניות.", "Downloads the latest virus definitions."),
            Consequences = new("דורש אינטרנט.", "Requires internet."),
            CommandDisplay = "\"%ProgramFiles%\\Windows Defender\\MpCmdRun.exe\" -SignatureUpdate",
            Reversibility = Reversibility.NotApplicable, Timeout = TimeSpan.FromMinutes(15),
        },
        new()
        {
            Id = "firewall.enable", Module = ModuleKind.Security,
            Title = new("הפעלת חומת האש של Windows", "Enable Windows Firewall"),
            Purpose = new("מפעיל מחדש פרופיל חומת אש כבוי.", "Turns a disabled firewall profile back on."),
            Consequences = new("תוכנות שהסתמכו על חומת אש כבויה עלולות לבקש הרשאה.", "Programs that relied on a disabled firewall may prompt for access."),
            CommandDisplay = "Set-NetFirewallProfile -Profile {profile} -Enabled True",
            RequiresAdmin = true, Reversibility = Reversibility.NotApplicable, // undo would disable a security feature – never offered
            Parameters = new[] { new ParamSpec("profile", ParamKind.Enum, Allowed: new[] { "Domain", "Private", "Public" }) },
        },

        // ---------- Backup ----------
        new()
        {
            Id = "restorepoint.create", Module = ModuleKind.Backup,
            Title = new("יצירת נקודת שחזור", "Create a restore point"),
            Purpose = new("שומר את מצב קובצי המערכת וההגדרות לפני שינויים.", "Saves system files and settings before changes."),
            Consequences = new("Windows מגביל יצירה לנקודה אחת ב-24 שעות כברירת מחדל. אינה מגבה קבצים אישיים.", "Windows limits creation to one point per 24 hours by default. Does not back up personal files."),
            CommandDisplay = "Checkpoint-Computer -Description 'SY PC Optimizer' -RestorePointType MODIFY_SETTINGS",
            RequiresAdmin = true, Reversibility = Reversibility.NotApplicable, Timeout = TimeSpan.FromMinutes(10),
        },
        new()
        {
            Id = "restore.enableProtection", Module = ModuleKind.Backup,
            Title = new("הפעלת הגנת מערכת בכונן", "Enable System Protection on drive"),
            Purpose = new("מאפשר ל-Windows ליצור נקודות שחזור בכונן המערכת.", "Allows Windows to create restore points on the system drive."),
            Consequences = new("משתמש בחלק קטן מנפח הדיסק לנקודות שחזור.", "Uses a small share of disk space for restore points."),
            CommandDisplay = "Enable-ComputerRestore -Drive '{drive}:\\'",
            RequiresAdmin = true, Reversibility = Reversibility.NotApplicable, // undo would delete restore points – never offered
            Parameters = new[] { new ParamSpec("drive", ParamKind.Regex, Pattern: DriveLetter) },
        },

        // ---------- Repair center ----------
        new()
        {
            Id = "repair.sfc", Module = ModuleKind.Repair,
            Title = new("בדיקת קובצי מערכת (SFC)", "System File Checker (SFC)"),
            Purpose = new("בודק את שלמות קובצי המערכת המוגנים ומחליף קבצים פגומים בעותק תקין.", "Verifies protected system files and replaces corrupted ones with a good copy."),
            Consequences = new("נמשך 10–30 דקות. מחליף רק קובצי מערכת של Microsoft.", "Takes 10–30 minutes. Only replaces Microsoft system files."),
            CommandDisplay = "sfc.exe /scannow",
            RequiresAdmin = true, Reversibility = Reversibility.Irreversible, Reboot = RebootNeed.Maybe, Significant = true, Timeout = TimeSpan.FromMinutes(60),
        },
        new()
        {
            Id = "repair.dismScan", Module = ModuleKind.Repair,
            Title = new("בדיקת תמונת Windows (DISM ScanHealth)", "Windows image check (DISM ScanHealth)"),
            Purpose = new("בודק אם מאגר הרכיבים של Windows פגום. קריאה בלבד.", "Checks whether the Windows component store is corrupted. Read-only."),
            Consequences = new("אינו משנה את המערכת.", "Does not change the system."),
            CommandDisplay = "DISM.exe /Online /Cleanup-Image /ScanHealth",
            RequiresAdmin = true, Reversibility = Reversibility.NotApplicable, ChangesSystem = false, Timeout = TimeSpan.FromMinutes(60),
        },
        new()
        {
            Id = "repair.dismRestore", Module = ModuleKind.Repair,
            Title = new("תיקון תמונת Windows (DISM RestoreHealth)", "Windows image repair (DISM RestoreHealth)"),
            Purpose = new("מתקן את מאגר הרכיבים באמצעות Windows Update. מומלץ לפני SFC אם SFC נכשל.", "Repairs the component store using Windows Update. Recommended before SFC if SFC fails."),
            Consequences = new("דורש אינטרנט ועשוי להימשך זמן רב.", "Requires internet and may take a long time."),
            CommandDisplay = "DISM.exe /Online /Cleanup-Image /RestoreHealth",
            RequiresAdmin = true, Reversibility = Reversibility.Irreversible, Reboot = RebootNeed.Maybe, Significant = true, Timeout = TimeSpan.FromMinutes(120),
        },
        new()
        {
            Id = "repair.chkdskScan", Module = ModuleKind.Repair,
            Title = new("בדיקת דיסק (CHKDSK – מצב בדיקה בלבד)", "Disk check (CHKDSK – read-only)"),
            Purpose = new("בודק שגיאות במערכת הקבצים בלי לתקן. יש להפעיל תיקון רק לאחר בדיקה וגיבוי.", "Checks the file system without fixing. Run a repair only after checking and backing up."),
            Consequences = new("קריאה בלבד; אינו משנה את הכונן.", "Read-only; does not modify the drive."),
            CommandDisplay = "chkdsk.exe {drive}:",
            RequiresAdmin = true, Reversibility = Reversibility.NotApplicable, ChangesSystem = false, Timeout = TimeSpan.FromMinutes(90),
            Parameters = new[] { new ParamSpec("drive", ParamKind.Regex, Pattern: DriveLetter) },
        },
        new()
        {
            Id = "repair.chkdskSchedule", Module = ModuleKind.Repair,
            Title = new("תזמון תיקון דיסק (CHKDSK /F) באתחול הבא", "Schedule disk repair (CHKDSK /F) at next boot"),
            Purpose = new("מתקן שגיאות מערכת קבצים שנמצאו בבדיקה. יש לגבות קודם.", "Fixes file-system errors found by the check. Back up first."),
            Consequences = new("מתבצע באתחול הבא ועשוי להימשך זמן רב. בכונן תקול פיזית עלול להחמיר — גבו קודם.", "Runs at next boot and may take long. On a physically failing drive it may make things worse — back up first."),
            CommandDisplay = "fsutil.exe dirty set {drive}:  → CHKDSK /F runs at next boot",
            RequiresAdmin = true, Reversibility = Reversibility.Irreversible, Reboot = RebootNeed.Yes, Significant = true, ProOnly = true,
            Parameters = new[] { new ParamSpec("drive", ParamKind.Regex, Pattern: DriveLetter) },
        },
        new()
        {
            Id = "repair.windowsUpdateReset", Module = ModuleKind.Repair,
            Title = new("איפוס רכיבי Windows Update", "Reset Windows Update components"),
            Purpose = new("עוצר את שירותי העדכון, משנה שם לתיקיות המטמון (SoftwareDistribution, catroot2) ומפעיל מחדש.", "Stops update services, renames the cache folders (SoftwareDistribution, catroot2) and restarts them."),
            Consequences = new("היסטוריית העדכונים המוצגת תתאפס; העדכונים יורדו מחדש. התיקיות הישנות נשמרות בשם .bak.", "Displayed update history resets; updates are downloaded again. Old folders are kept with a .bak name."),
            CommandDisplay = "net stop wuauserv/bits/cryptsvc → ren SoftwareDistribution, catroot2 → net start",
            RequiresAdmin = true, Reversibility = Reversibility.PartiallyReversible, Reboot = RebootNeed.Maybe, Significant = true, Timeout = TimeSpan.FromMinutes(10),
        },
        new()
        {
            Id = "repair.spoolerClear", Module = ModuleKind.Repair,
            Title = new("ניקוי תור הדפסה תקוע", "Clear stuck print queue"),
            Purpose = new("עוצר את שירות ההדפסה, מוחק עבודות תקועות ומפעיל אותו מחדש.", "Stops the print spooler, deletes stuck jobs and restarts it."),
            Consequences = new("כל עבודות ההדפסה הממתינות יימחקו.", "All pending print jobs are deleted."),
            CommandDisplay = "net stop spooler → del %SystemRoot%\\System32\\spool\\PRINTERS\\* → net start spooler",
            RequiresAdmin = true, Reversibility = Reversibility.Irreversible,
        },
        new()
        {
            Id = "repair.spoolerRestart", Module = ModuleKind.Repair,
            Title = new("רענון שירות המדפסת", "Restart print spooler"),
            Purpose = new("מפעיל מחדש את שירות ההדפסה.", "Restarts the print spooler service."),
            Consequences = new("הדפסות פעילות עלולות להיקטע.", "Active print jobs may be interrupted."),
            CommandDisplay = "Restart-Service -Name Spooler -Force",
            RequiresAdmin = true, Reversibility = Reversibility.NotApplicable,
        },
        new()
        {
            Id = "net.flushDns", Module = ModuleKind.Network,
            Title = new("ניקוי מטמון DNS", "Flush DNS cache"),
            Purpose = new("מוחק רשומות DNS שמורות שעלולות להיות שגויות.", "Clears cached DNS records that may be stale."),
            Consequences = new("בטוח; הטעינה הראשונה של אתרים תהיה איטית במעט.", "Safe; the first load of sites will be slightly slower."),
            CommandDisplay = "ipconfig.exe /flushdns",
            Reversibility = Reversibility.NotApplicable,
        },
        new()
        {
            Id = "net.renewIp", Module = ModuleKind.Network,
            Title = new("חידוש כתובת IP (DHCP)", "Renew IP address (DHCP)"),
            Purpose = new("מבקש מהנתב כתובת חדשה.", "Requests a new address from the router."),
            Consequences = new("החיבור יתנתק לכמה שניות.", "The connection drops for a few seconds."),
            CommandDisplay = "ipconfig.exe /release && ipconfig.exe /renew",
            Reversibility = Reversibility.NotApplicable, Timeout = TimeSpan.FromMinutes(3),
        },
        new()
        {
            Id = "net.resetWinsock", Module = ModuleKind.Network,
            Title = new("איפוס Winsock ו-TCP/IP", "Reset Winsock and TCP/IP"),
            Purpose = new("מחזיר את מחסנית הרשת לברירת מחדל כאשר יש תקלת תקשורת עיקשת.", "Restores the network stack defaults for persistent connectivity faults."),
            Consequences = new("הגדרות IP ידניות ותוכנות VPN/סינון עלולות לדרוש הגדרה מחדש. נדרש אתחול.", "Manual IP settings and VPN/filter software may need reconfiguration. Reboot required."),
            CommandDisplay = "netsh winsock reset && netsh int ip reset",
            RequiresAdmin = true, Reversibility = Reversibility.Irreversible, Reboot = RebootNeed.Yes, Significant = true, ProOnly = true,
        },
        new()
        {
            Id = "service.restart", Module = ModuleKind.Repair,
            Title = new("הפעלה מחדש של שירות Windows", "Restart a Windows service"),
            Purpose = new("מפעיל מחדש שירות שאמור לרוץ ונמצא עצור או תקוע.", "Restarts a service that should run and is stopped or stuck."),
            Consequences = new("פעולות התלויות בשירות ייקטעו לרגע.", "Operations depending on the service pause briefly."),
            CommandDisplay = "Restart-Service -Name '{name}' -Force",
            RequiresAdmin = true, Reversibility = Reversibility.NotApplicable,
            Parameters = new[] { new ParamSpec("name", ParamKind.Regex, Pattern: ServiceName) },
        },

        // ---------- Scheduling ----------
        new()
        {
            Id = "schedule.create", Module = ModuleKind.System,
            Title = new("תזמון סריקת תחזוקה", "Schedule maintenance scan"),
            Purpose = new("יוצר משימה ב-Task Scheduler שמריצה סריקה בלבד (ללא שינויים).", "Creates a Task Scheduler task that runs a scan only (no changes)."),
            Consequences = new("הסריקה רצה ברקע בזמן שנקבע. תוצאות נשמרות בהיסטוריה.", "The scan runs in the background at the chosen time. Results are saved to history."),
            CommandDisplay = "schtasks /Create /TN \"SY PC Optimizer\\{frequency}\" /SC {frequency} /ST {time}",
            Reversibility = Reversibility.Reversible,
            Parameters = new[] { new ParamSpec("frequency", ParamKind.Enum, Allowed: new[] { "DAILY", "WEEKLY", "MONTHLY" }), new ParamSpec("time", ParamKind.Time), new ParamSpec("mode", ParamKind.Enum, Allowed: new[] { "Quick", "Deep" }) },
        },
        new()
        {
            Id = "schedule.delete", Module = ModuleKind.System,
            Title = new("ביטול סריקה מתוזמנת", "Remove scheduled scan"),
            Purpose = new("מוחק את המשימה המתוזמנת.", "Deletes the scheduled task."),
            Consequences = new("הסריקות האוטומטיות ייפסקו.", "Automatic scans stop."),
            CommandDisplay = "schtasks /Delete /TN \"SY PC Optimizer\\{frequency}\" /F",
            Reversibility = Reversibility.Reversible,
            Parameters = new[] { new ParamSpec("frequency", ParamKind.Enum, Allowed: new[] { "DAILY", "WEEKLY", "MONTHLY" }) },
        },
    };

    static readonly Dictionary<string, ActionDefinition> ById = All.ToDictionary(a => a.Id, StringComparer.Ordinal);

    public static ActionDefinition? Get(string id) => ById.GetValueOrDefault(id);

    public static bool Exists(string id) => ById.ContainsKey(id);

    /// <summary>Validates an action request against the allow-list and parameter specs.</summary>
    public static ValidationResult Validate(string actionId, IReadOnlyDictionary<string, string> parameters, ScanMode mode = ScanMode.Pro)
    {
        if (!ById.TryGetValue(actionId, out var def)) return ValidationResult.Fail($"Unknown action '{actionId}'.");
        if (def.ProOnly && mode != ScanMode.Pro) return ValidationResult.Fail($"Action '{actionId}' is available in technician PRO mode only.");

        foreach (var key in parameters.Keys)
            if (!def.Parameters.Any(p => p.Name == key))
                return ValidationResult.Fail($"Unexpected parameter '{key}'.");

        foreach (var spec in def.Parameters)
        {
            if (!parameters.TryGetValue(spec.Name, out var value) || string.IsNullOrEmpty(value))
            {
                if (spec.Required) return ValidationResult.Fail($"Missing parameter '{spec.Name}'.");
                continue;
            }
            if (value.IndexOf('\0') >= 0) return ValidationResult.Fail($"Invalid characters in '{spec.Name}'.");
            var r = ValidateParam(spec, value);
            if (!r.Ok) return r;
        }

        if (actionId == "service.setStartType" && ProtectedServices.Contains(parameters["name"]))
            return ValidationResult.Fail($"Service '{parameters["name"]}' is a protected security/system service and cannot be changed.");

        return ValidationResult.Success;
    }

    static ValidationResult ValidateParam(ParamSpec spec, string value)
    {
        switch (spec.Kind)
        {
            case ParamKind.Enum:
                return spec.Allowed!.Contains(value, StringComparer.Ordinal) ? ValidationResult.Success : ValidationResult.Fail($"Value not allowed for '{spec.Name}'.");
            case ParamKind.Regex:
                return Regex.IsMatch(value, spec.Pattern!, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)) ? ValidationResult.Success : ValidationResult.Fail($"Invalid format for '{spec.Name}'.");
            case ParamKind.IntRange:
                return int.TryParse(value, out var n) && n >= spec.Min && n <= spec.Max ? ValidationResult.Success : ValidationResult.Fail($"Out of range '{spec.Name}'.");
            case ParamKind.Time:
                return Regex.IsMatch(value, "^([01][0-9]|2[0-3]):[0-5][0-9]$") ? ValidationResult.Success : ValidationResult.Fail($"Invalid time '{spec.Name}'.");
            case ParamKind.AbsolutePath:
                return PathGuard.Check(value);
            case ParamKind.PathList:
                var paths = value.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (paths.Length == 0 || paths.Length > 100_000) return ValidationResult.Fail("Empty or too long path list.");
                foreach (var p in paths)
                {
                    var r = PathGuard.Check(p);
                    if (!r.Ok) return r;
                }
                return ValidationResult.Success;
        }
        return ValidationResult.Fail("Unsupported parameter kind.");
    }
}

/// <summary>Rejects paths that point at system areas. Used for any user-selected file operation.</summary>
public static class PathGuard
{
    static readonly string[] ForbiddenSegments =
    {
        @"\Windows\", @"\Program Files\", @"\Program Files (x86)\", @"\ProgramData\Microsoft\", @"\System Volume Information\",
        @"\$Recycle.Bin\", @"\Recovery\", @"\Boot\", @"\EFI\", @"\AppData\Roaming\Microsoft\Credentials\", @"\AppData\Local\Microsoft\Credentials\",
        @"\AppData\Roaming\Microsoft\Protect\", @"\AppData\Local\Microsoft\Vault\", @"\AppData\Roaming\Microsoft\Crypto\", @"\AppData\Roaming\Microsoft\SystemCertificates\",
    };

    static readonly string[] ForbiddenNames = { "pagefile.sys", "hiberfil.sys", "swapfile.sys", "ntuser.dat", "bootmgr", "Login Data", "Cookies", "Web Data", "key4.db", "logins.json", "cookies.sqlite", "places.sqlite" };

    public static ValidationResult Check(string path)
    {
        if (path.Length < 4 || path.Length > 32_000) return ValidationResult.Fail("Invalid path length.");
        if (path.IndexOfAny(new[] { '\0', '\r', '\n', '*', '?', '"', '<', '>', '|' }) >= 0) return ValidationResult.Fail("Invalid characters in path.");
        // Require fully-qualified Windows path: X:\...
        if (!(char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] == '\\')) return ValidationResult.Fail("Path must be absolute (X:\\...).");
        if (path.Contains(@"\..\", StringComparison.Ordinal) || path.EndsWith(@"\..", StringComparison.Ordinal)) return ValidationResult.Fail("Relative segments are not allowed.");
        var probe = path.Substring(2) + (path.EndsWith('\\') ? "" : "\\");
        foreach (var seg in ForbiddenSegments)
            if (probe.Contains(seg, StringComparison.OrdinalIgnoreCase) && probe.IndexOf(seg, StringComparison.OrdinalIgnoreCase) == FirstSegmentIndex(probe, seg))
                return ValidationResult.Fail($"Protected location: {seg.Trim('\\')}");
        var name = path.Split('\\').Last();
        if (ForbiddenNames.Contains(name, StringComparer.OrdinalIgnoreCase)) return ValidationResult.Fail($"Protected file: {name}");
        var depth = path.TrimEnd('\\').Count(c => c == '\\');
        if (depth < 2) return ValidationResult.Fail("Refusing to operate on a drive root or top-level folder.");
        return ValidationResult.Success;
    }

    // Windows / Program Files must be blocked only at drive root level (\Windows\), while user/AppData segments can appear deeper.
    static int FirstSegmentIndex(string probe, string seg)
    {
        var idx = probe.IndexOf(seg, StringComparison.OrdinalIgnoreCase);
        var rootOnly = seg is @"\Windows\" or @"\Program Files\" or @"\Program Files (x86)\" or @"\ProgramData\Microsoft\" or @"\System Volume Information\" or @"\$Recycle.Bin\" or @"\Recovery\" or @"\Boot\" or @"\EFI\";
        return rootOnly ? (idx == 0 ? 0 : -1) : idx;
    }
}
