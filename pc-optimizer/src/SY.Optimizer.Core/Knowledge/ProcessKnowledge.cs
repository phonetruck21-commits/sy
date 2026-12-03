using SY.Optimizer.Core.Models;

namespace SY.Optimizer.Core.Knowledge;

/// <summary>Plain-language explanations for common processes. Unknown processes are explained as "unknown", never as malicious.</summary>
public static class ProcessKnowledge
{
    public sealed record Entry(Bi Role, Bi Advice, bool IsSystem);

    static readonly Dictionary<string, Entry> Map = new(StringComparer.OrdinalIgnoreCase)
    {
        ["System"] = new(new("ליבת Windows (Kernel) ומנהלי התקנים.", "Windows kernel and drivers."), new("עומס גבוה מתמשך מעיד לרוב על מנהל התקן בעייתי – עדכן מנהלי התקנים.", "Sustained high load usually indicates a faulty driver – update drivers."), true),
        ["Memory Compression"] = new(new("דחיסת זיכרון של Windows לחיסכון ב-RAM.", "Windows memory compression to save RAM."), new("שימוש גבוה מעיד על מחסור ב-RAM, לא על תקלה.", "High usage indicates RAM pressure, not a fault."), true),
        ["svchost"] = new(new("מארח שירותי Windows (מספר שירותים בתהליך אחד).", "Host process for Windows services."), new("בדוק איזה שירות בתוך התהליך צורך משאבים (Windows Update, Defender וכו').", "Check which hosted service is consuming resources (Windows Update, Defender, etc.)."), true),
        ["MsMpEng"] = new(new("מנוע הסריקה של Microsoft Defender.", "Microsoft Defender scanning engine."), new("עומס זמני בזמן סריקה תקין. אין להשבית את Defender.", "Temporary load during scans is normal. Do not disable Defender."), true),
        ["MpDefenderCoreService"] = new(new("רכיב ליבה של Microsoft Defender.", "Microsoft Defender core component."), new("רכיב אבטחה – אין להשבית.", "Security component – do not disable."), true),
        ["SearchIndexer"] = new(new("אינדוקס החיפוש של Windows.", "Windows Search indexer."), new("עומס גבוה לאחר התקנה או העתקת קבצים רבים הוא זמני.", "High load after setup or copying many files is temporary."), true),
        ["TiWorker"] = new(new("התקנת עדכוני Windows (Modules Installer Worker).", "Windows update installer worker."), new("מסיים לרוב לבד. אם נמשך שעות – הרץ תיקון Windows Update.", "Usually finishes on its own. If it lasts hours – run Windows Update repair."), true),
        ["TrustedInstaller"] = new(new("שירות התקנת רכיבי Windows.", "Windows Modules Installer service."), new("פעיל בזמן עדכונים.", "Active during updates."), true),
        ["wuauclt"] = new(new("לקוח Windows Update.", "Windows Update client."), new("פעיל בזמן חיפוש עדכונים.", "Active while checking for updates."), true),
        ["explorer"] = new(new("סייר הקבצים ושולחן העבודה.", "File Explorer and desktop shell."), new("עומס חריג נגרם לרוב מתוספי סייר של צד שלישי.", "Abnormal load is usually caused by third-party shell extensions."), true),
        ["dwm"] = new(new("מנהל החלונות והאפקטים הגרפיים.", "Desktop Window Manager."), new("עומס גבוה – עדכן את מנהל ההתקן של כרטיס המסך.", "High load – update the graphics driver."), true),
        ["csrss"] = new(new("תהליך מערכת קריטי של Windows.", "Critical Windows system process."), new("אין לסגור.", "Do not terminate."), true),
        ["lsass"] = new(new("אימות משתמשים ואבטחה מקומית.", "Local security authority."), new("אין לסגור. עומס גבוה חריג מחייב בדיקת אבטחה.", "Do not terminate. Unusual high load warrants a security check."), true),
        ["services"] = new(new("מנהל השירותים של Windows.", "Service Control Manager."), new("אין לסגור.", "Do not terminate."), true),
        ["wininit"] = new(new("אתחול Windows.", "Windows start-up process."), new("אין לסגור.", "Do not terminate."), true),
        ["winlogon"] = new(new("ניהול כניסה ויציאה של משתמשים.", "User logon management."), new("אין לסגור.", "Do not terminate."), true),
        ["smss"] = new(new("מנהל ההפעלה של Windows.", "Session manager."), new("אין לסגור.", "Do not terminate."), true),
        ["Registry"] = new(new("תהליך הרישום של Windows.", "Windows registry process."), new("תהליך מערכת.", "System process."), true),
        ["WmiPrvSE"] = new(new("ספק WMI – משמש תוכנות לקריאת נתוני מערכת.", "WMI provider host."), new("עומס מתמשך נגרם מתוכנה שמבצעת שאילתות רבות.", "Sustained load comes from software making many queries."), true),
        ["audiodg"] = new(new("מנוע השמע של Windows.", "Windows audio engine."), new("עומס גבוה – בדוק אפקטים/מנהלי התקן של כרטיס הקול.", "High load – check audio enhancements/drivers."), true),
        ["spoolsv"] = new(new("שירות ההדפסה.", "Print spooler."), new("עומס חריג – נקה את תור ההדפסה.", "Abnormal load – clear the print queue."), true),
        ["SgrmBroker"] = new(new("רכיב אבטחת מערכת של Windows.", "Windows System Guard broker."), new("רכיב אבטחה.", "Security component."), true),
        ["SecurityHealthService"] = new(new("מרכז האבטחה של Windows.", "Windows Security health service."), new("רכיב אבטחה – אין להשבית.", "Security component – do not disable."), true),
        ["CompPkgSrv"] = new(new("שירות רכיבי Windows.", "Windows component package service."), new("תהליך מערכת.", "System process."), true),
        ["RuntimeBroker"] = new(new("ניהול הרשאות לאפליקציות Store.", "Permission broker for Store apps."), new("עומס גבוה – בדוק איזו אפליקציה פעילה.", "High load – check which app is active."), true),
        ["ShellExperienceHost"] = new(new("תפריט התחל ומרכז ההודעות.", "Start menu and notification UI."), new("תהליך מערכת.", "System process."), true),
        ["StartMenuExperienceHost"] = new(new("תפריט התחל.", "Start menu."), new("תהליך מערכת.", "System process."), true),
        ["SearchHost"] = new(new("ממשק החיפוש של Windows.", "Windows search UI."), new("תהליך מערכת.", "System process."), true),
        ["ctfmon"] = new(new("תמיכת מקלדת ושפות קלט.", "Keyboard and input language support."), new("נדרש למעבר שפות (עברית/אנגלית).", "Needed for input language switching."), true),
        ["fontdrvhost"] = new(new("מנהל גופנים של Windows.", "Windows font driver host."), new("תהליך מערכת.", "System process."), true),
        ["sihost"] = new(new("מארח חוויית המשתמש.", "Shell infrastructure host."), new("תהליך מערכת.", "System process."), true),
        ["taskhostw"] = new(new("מארח משימות מתוזמנות.", "Host for scheduled tasks."), new("תהליך מערכת.", "System process."), true),
        ["MoUsoCoreWorker"] = new(new("מתזמן עדכוני Windows.", "Windows update orchestrator."), new("פעיל בזמן עדכונים.", "Active during updates."), true),
        ["OneDrive"] = new(new("סנכרון קבצים ל-OneDrive.", "OneDrive file sync."), new("עומס בזמן סנכרון קבצים רבים תקין. ניתן להשהות סנכרון.", "Load while syncing many files is normal. Sync can be paused."), false),
        ["chrome"] = new(new("דפדפן Google Chrome (תהליך לכל לשונית/תוסף).", "Google Chrome browser (one process per tab/extension)."), new("סגור לשוניות ותוספים לא נחוצים.", "Close unneeded tabs and extensions."), false),
        ["msedge"] = new(new("דפדפן Microsoft Edge.", "Microsoft Edge browser."), new("סגור לשוניות ותוספים לא נחוצים. בדוק 'האצת הפעלה' בהגדרות.", "Close unneeded tabs and extensions. Check 'Startup boost' in settings."), false),
        ["firefox"] = new(new("דפדפן Mozilla Firefox.", "Mozilla Firefox browser."), new("סגור לשוניות ותוספים לא נחוצים.", "Close unneeded tabs and extensions."), false),
        ["Teams"] = new(new("Microsoft Teams.", "Microsoft Teams."), new("צרכן זיכרון משמעותי. ניתן לבטל הפעלה אוטומטית.", "Significant memory user. Auto-start can be disabled."), false),
        ["ms-teams"] = new(new("Microsoft Teams (חדש).", "Microsoft Teams (new)."), new("ניתן לבטל הפעלה אוטומטית.", "Auto-start can be disabled."), false),
        ["Discord"] = new(new("Discord.", "Discord."), new("ניתן לבטל הפעלה אוטומטית.", "Auto-start can be disabled."), false),
        ["Spotify"] = new(new("Spotify.", "Spotify."), new("ניתן לבטל הפעלה אוטומטית.", "Auto-start can be disabled."), false),
        ["steam"] = new(new("לקוח Steam.", "Steam client."), new("ניתן לבטל הפעלה אוטומטית.", "Auto-start can be disabled."), false),
        ["Widgets"] = new(new("ווידג'טים של Windows.", "Windows Widgets."), new("ניתן לכבות בהגדרות שורת המשימות.", "Can be turned off in taskbar settings."), false),
        ["PhoneExperienceHost"] = new(new("קישור לטלפון (Phone Link).", "Phone Link."), new("ניתן לכבות אם אינו בשימוש.", "Can be turned off if unused."), false),
        ["SYOptimizer"] = new(new("S.Y PC OPTIMIZER AI (תוכנה זו).", "S.Y PC OPTIMIZER AI (this program)."), new("עומס זמני בזמן סריקה.", "Temporary load during a scan."), false),
    };

    public static Entry? Find(string processName)
    {
        var n = processName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? processName[..^4] : processName;
        return Map.GetValueOrDefault(n);
    }

    public static Bi Explain(string processName, string? company, string? description)
    {
        var e = Find(processName);
        if (e is not null) return e.Role;
        var desc = string.IsNullOrWhiteSpace(description) ? null : description;
        var comp = string.IsNullOrWhiteSpace(company) ? null : company;
        if (desc is not null || comp is not null)
            return new($"{desc ?? processName}{(comp is null ? "" : $" (יצרן: {comp})")}.", $"{desc ?? processName}{(comp is null ? "" : $" (publisher: {comp})")}.");
        return new("תהליך שאינו מוכר למאגר המקומי. שם לא מוכר אינו מעיד על נוזקה – בדוק נתיב וחתימה.",
                   "Process not in the local knowledge base. An unfamiliar name does not indicate malware – check path and signature.");
    }
}
