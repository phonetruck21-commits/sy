using SY.Optimizer.Core.Models;
using SY.Optimizer.Core.Snapshot;

namespace SY.Optimizer.Core.Diagnostics.Rules;

public sealed class SystemRules : IRuleSet
{
    public ModuleKind Module => ModuleKind.System;

    // Support thresholds as known at release (see docs/LIMITATIONS.md). Windows 10 mainstream support ended 14 Oct 2025.
    public const int Win11MinSupportedBuild = 26200; // 25H2 (Home/Pro). 24H2 (26100) Home/Pro support ended Oct 2026.
    public const int Win11MinRecentBuild = 26100;

    public IEnumerable<Finding> Evaluate(SystemSnapshot s, DateTimeOffset now)
    {
        var m = s.Machine;
        if (m.PendingReboot == true)
            yield return F.Make("sys.pendingReboot", "", Module, Severity.Medium, Confidence.High, "Registry: CBS/WindowsUpdate RebootRequired, PendingFileRenameOperations",
                new("המחשב ממתין לאתחול", "A restart is pending"),
                new("עדכונים או התקנות ממתינים להשלמה באתחול. עד אז חלק מהתיקונים לא נכנסים לתוקף והמערכת עלולה להיות איטית או לא יציבה.", "Updates or installs are waiting for a restart. Until then some fixes are not applied and the system may be slow or unstable."),
                new("שמור את העבודה ואתחל את המחשב, ואז הרץ סריקה חוזרת.", "Save your work, restart, then scan again."),
                F.NoChangeRisk, new("השלמת עדכונים ושיפור יציבות.", "Completes updates and improves stability."),
                evidence: ("reasons", string.Join(", ", m.PendingRebootReasons)));

        if (m.Uptime is { } up && up.TotalDays >= 14)
            yield return F.Make("sys.uptime", "", Module, Severity.Low, Confidence.High, "WMI Win32_OperatingSystem.LastBootUpTime",
                new("המחשב לא אותחל זמן רב", "PC has not been restarted for a long time"),
                new($"המחשב פועל ברצף {(int)up.TotalDays} ימים. 'הפעלה מהירה' של Windows אינה מאתחלת את הליבה בכיבוי רגיל.", $"The PC has been running for {(int)up.TotalDays} days. Windows Fast Startup does not reset the kernel on a normal shutdown."),
                new("בצע 'הפעלה מחדש' (Restart) ולא רק כיבוי.", "Use Restart rather than Shut down."),
                F.NoChangeRisk, new("שחרור זיכרון ורענון מנהלי התקנים.", "Frees memory and refreshes drivers."),
                evidence: ("uptime", Fmt.Duration(up)));

        if (int.TryParse(m.OsBuild, out var build))
        {
            var isWin11 = build >= 22000;
            if (!isWin11)
                yield return F.Make("sys.os.win10", "", Module, Severity.High, Confidence.Medium, "WMI Win32_OperatingSystem.BuildNumber",
                    new("Windows 10 – התמיכה הסתיימה", "Windows 10 – support has ended"),
                    new("התמיכה הרגילה ב-Windows 10 הסתיימה ב-14 באוקטובר 2025. ללא תוכנית ESU בתשלום המחשב לא מקבל עדכוני אבטחה. לא ניתן לאמת מכאן הרשמה ל-ESU.", "Windows 10 mainstream support ended on 14 October 2025. Without a paid ESU plan the PC no longer gets security updates. ESU enrolment cannot be verified here."),
                    new("בדוק תאימות לשדרוג ל-Windows 11 (TPM 2.0, Secure Boot, מעבד נתמך) או הרשמה ל-ESU.", "Check Windows 11 upgrade eligibility (TPM 2.0, Secure Boot, supported CPU) or enrol in ESU."),
                    new("שדרוג מערכת הפעלה מחייב גיבוי מלא לפני הביצוע.", "An OS upgrade requires a full backup first."),
                    new("קבלת עדכוני אבטחה.", "Receive security updates."), evidence: ("build", m.OsBuild!));
            else if (build < Win11MinRecentBuild)
                yield return F.Make("sys.os.oldWin11", "", Module, Severity.Medium, Confidence.High, "WMI Win32_OperatingSystem.BuildNumber",
                    new("גרסת Windows 11 ישנה שאינה נתמכת", "Unsupported older Windows 11 version"),
                    new($"גרסה {m.OsDisplayVersion ?? m.OsBuild} כבר לא מקבלת עדכוני אבטחה במהדורות Home/Pro.", $"Version {m.OsDisplayVersion ?? m.OsBuild} no longer receives security updates on Home/Pro editions."),
                    new("התקן את עדכון התכונות האחרון דרך Windows Update.", "Install the latest feature update via Windows Update."),
                    new("עדכון תכונות גדול – מומלץ גיבוי לפני.", "A large feature update – back up first."), new("קבלת עדכוני אבטחה.", "Receive security updates."), evidence: ("build", m.OsBuild!));
            else if (build < Win11MinSupportedBuild)
                yield return F.Make("sys.os.featureUpdate", "", Module, Severity.Low, Confidence.Medium, "WMI Win32_OperatingSystem.BuildNumber",
                    new("קיים עדכון תכונות חדש יותר ל-Windows", "A newer Windows feature update is available"),
                    new($"גרסה {m.OsDisplayVersion ?? m.OsBuild} מתקרבת לסוף התמיכה או הגיעה אליו במהדורות Home/Pro. במהדורות Enterprise/Education התמיכה ארוכה יותר.", $"Version {m.OsDisplayVersion ?? m.OsBuild} is at or near end of support on Home/Pro. Enterprise/Education editions have longer support."),
                    new("בדוק ב-Windows Update את עדכון התכונות האחרון.", "Check Windows Update for the latest feature update."),
                    F.NoChangeRisk, new("המשך קבלת עדכוני אבטחה.", "Continued security updates."), evidence: ("build", m.OsBuild!));
        }
        else s.Gap(Module, "OS build", "מספר גרסת Windows לא זמין", "Windows build number not available");
    }
}
