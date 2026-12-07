using SY.Optimizer.Core.Models;
using SY.Optimizer.Core.Snapshot;

namespace SY.Optimizer.Core.Diagnostics.Rules;

public sealed class StartupRules : IRuleSet
{
    public ModuleKind Module => ModuleKind.Startup;

    static FixProposal Disable(StartupItem i) => FixProposal.Of("startup.disable", ("source", i.Source.ToString()), ("name", i.Name), ("location", i.Location));

    public IEnumerable<Finding> Evaluate(SystemSnapshot s, DateTimeOffset now)
    {
        if (s.StartupItems is { } items)
        {
            var enabled = items.Where(i => i.Enabled && i.Source != StartupSource.Service).ToList();
            var nonEssential = enabled.Where(i => i.Category != StartupCategory.Essential).ToList();
            if (nonEssential.Count > 8)
                yield return F.Make("startup.many", "", Module, nonEssential.Count > 15 ? Severity.Medium : Severity.Low, Confidence.High, "Registry Run keys, Startup folders, Task Scheduler (logon triggers)",
                    new($"{nonEssential.Count} תוכנות לא חיוניות עולות עם Windows", $"{nonEssential.Count} non-essential programs start with Windows"),
                    new("כל תוכנה שעולה אוטומטית מאריכה את זמן הכניסה וצורכת זיכרון ברקע.", "Every auto-starting program lengthens sign-in time and uses background memory."),
                    new("עבור על הרשימה במסך 'הפעלה' והשבת את מה שאינו נחוץ. ניתן לבטל כל השבתה.", "Review the list on the Startup page and disable what you don't need. Every change can be undone."),
                    F.NoChangeRisk, new("קיצור זמן האתחול.", "Shorter boot time."), evidence: ("count", nonEssential.Count.ToString()));

            foreach (var i in enabled)
            {
                switch (i.Category)
                {
                    case StartupCategory.Optional:
                        yield return F.Make("startup.optional", i.Key, Module, Severity.Low, Confidence.Medium, SourceOf(i),
                            new($"הפעלה אוטומטית אופציונלית: {i.Name}", $"Optional auto-start: {i.Name}"),
                            i.CategoryReason ?? Bi.Same(""),
                            new("השבת את ההפעלה האוטומטית אם אינך צריך את התוכנה מיד עם הכניסה.", "Disable auto-start if you don't need it right at sign-in."),
                            new("התוכנה לא תיפתח לבד (למשל התראות לא יוצגו עד שתפתח אותה).", "The program won't open by itself (e.g. no notifications until opened)."),
                            new("כניסה מהירה יותר וחיסכון בזיכרון.", "Faster sign-in and less memory use."), Disable(i),
                            ("command", i.Command), ("publisher", i.Publisher ?? "-"), ("signature", i.Signature.ToString()));
                        break;
                    case StartupCategory.Suspicious:
                        yield return F.Make("startup.suspicious", i.Key, Module, Severity.Medium, Confidence.Low, SourceOf(i),
                            new($"פריט הפעלה חשוד: {i.Name}", $"Suspicious startup item: {i.Name}"),
                            i.CategoryReason ?? Bi.Same(""),
                            new("בדוק את הקובץ (חתימה, יצרן, סריקת Defender). אם אינו מוכר – השבת והרץ סריקת Defender.", "Inspect the file (signature, publisher, Defender scan). If unknown – disable and run a Defender scan."),
                            new("אם זו תוכנה לגיטימית – היא לא תעלה אוטומטית עד שתבטל את השינוי.", "If legitimate, it won't auto-start until you undo the change."),
                            new("צמצום סיכון אבטחה.", "Reduced security risk."), Disable(i),
                            ("command", i.Command), ("signature", i.Signature.ToString()));
                        break;
                    case StartupCategory.NeedsReview when !i.FileExists:
                        yield return F.Make("startup.missing", i.Key, Module, Severity.Low, Confidence.High, SourceOf(i),
                            new($"פריט הפעלה שבור: {i.Name}", $"Broken startup item: {i.Name}"),
                            i.CategoryReason ?? Bi.Same(""),
                            new("השבת את הפריט – הוא מפנה לקובץ שאינו קיים.", "Disable the entry – it points to a file that doesn't exist."),
                            new("אין – הקובץ ממילא חסר.", "None – the file is missing anyway."), new("ניקוי שאריות.", "Cleans leftovers."), Disable(i), ("command", i.Command));
                        break;
                }
            }
        }

        if (s.Boot is { Records.Count: > 0 } boot)
        {
            var recent = boot.Records.Take(5).ToList();
            var avg = TimeSpan.FromMilliseconds(recent.Average(r => r.BootDuration.TotalMilliseconds));
            if (avg.TotalSeconds >= 60)
                yield return F.Make("startup.boot.slow", "", Module, avg.TotalSeconds >= 120 ? Severity.High : Severity.Medium, Confidence.High, boot.Source,
                    new("זמן אתחול ארוך", "Slow boot"),
                    new($"זמן האתחול הממוצע ב-{recent.Count} האתחולים האחרונים הוא {Fmt.Duration(avg)} (נמדד ע\"י Windows).", $"Average boot time over the last {recent.Count} boots is {Fmt.Duration(avg)} (measured by Windows)."),
                    new("השבת תוכנות הפעלה מיותרות. בכונן HDD – שדרוג ל-SSD הוא השיפור המשמעותי ביותר.", "Disable unnecessary startup apps. On an HDD – an SSD upgrade is the biggest improvement."),
                    F.NoChangeRisk, new("אתחול מהיר יותר.", "Faster boot."), evidence: ("avgBoot", Fmt.Duration(avg)));
        }

        if (s.Services is { } services)
        {
            var thirdAuto = services.Where(x => !x.IsMicrosoft && x.StartMode == "Auto" && !x.DelayedAutoStart).ToList();
            if (thirdAuto.Count > 12)
                yield return F.Make("startup.services.thirdParty", "", Module, Severity.Info, Confidence.Medium, "WMI Win32_Service",
                    new($"{thirdAuto.Count} שירותי צד שלישי עולים אוטומטית", $"{thirdAuto.Count} third-party services start automatically"),
                    new("שירותים של יצרנים שונים (עדכונים, רישוי, מנהלי התקן) עולים עם המערכת. חלקם נחוצים לחומרה.", "Services from various vendors (updaters, licensing, drivers) start with the system. Some are required for hardware."),
                    new("במצב טכנאי ניתן להעביר שירותי עדכון לא חיוניים להפעלה מושהית. שירותי אבטחה חסומים לשינוי.", "In technician mode non-essential updater services can be set to delayed start. Security services are locked."),
                    F.NoChangeRisk, new("אתחול מעט מהיר יותר.", "Slightly faster boot."), evidence: ("services", string.Join(", ", thirdAuto.Take(15).Select(x => x.Name))));
        }
    }

    static string SourceOf(StartupItem i) => i.Source switch
    {
        StartupSource.RegistryRunUser => @"Registry HKCU\Software\Microsoft\Windows\CurrentVersion\Run",
        StartupSource.RegistryRunMachine => @"Registry HKLM\Software\Microsoft\Windows\CurrentVersion\Run",
        StartupSource.RegistryRunMachine32 => @"Registry HKLM\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run",
        StartupSource.StartupFolderUser => "Startup folder (user)",
        StartupSource.StartupFolderCommon => "Startup folder (all users)",
        StartupSource.ScheduledTask => "Task Scheduler (logon/boot trigger)",
        _ => "Services",
    };
}
