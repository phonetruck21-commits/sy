using SY.Optimizer.Core.Knowledge;
using SY.Optimizer.Core.Models;
using SY.Optimizer.Core.Snapshot;

namespace SY.Optimizer.Core.Diagnostics.Rules;

/// <summary>Event log, crash and service health analysis (feeds the repair center).</summary>
public sealed class EventRules : IRuleSet
{
    public ModuleKind Module => ModuleKind.Repair;

    public IEnumerable<Finding> Evaluate(SystemSnapshot s, DateTimeOffset now)
    {
        var e = s.Events;
        if (e is null) yield break;

        foreach (var g in e.BugChecks.GroupBy(b => b.Code))
        {
            var (name, cause) = BugCheckCodes.Describe(g.Key);
            yield return F.Make("evt.bsod", g.Key, Module, Severity.High, Confidence.High, "System log: BugCheck 1001 / WER",
                new($"מסך כחול ({name}) – {g.Count()} פעמים", $"Blue screen ({name}) – {g.Count()} time(s)"),
                new($"קוד {g.Key}: {cause.He} אחרון: {Fmt.Date(g.Max(x => x.Time))}.", $"Code {g.Key}: {cause.En} Last: {Fmt.Date(g.Max(x => x.Time))}."),
                new("עדכן Windows ומנהלי התקנים (במיוחד גרפיקה, רשת ואחסון), בדוק דיסק וזיכרון. במצב PRO ניתן לנתח את קובצי ה-Dump.", "Update Windows and drivers (especially graphics, network and storage), check disk and memory. In PRO mode, dump files can be analysed."),
                F.NoChangeRisk, new("יציבות המערכת.", "System stability."), evidence: new[] { ("count", g.Count().ToString()), ("dumps", string.Join("; ", g.Select(x => x.DumpFile).Where(x => x is not null).Take(3))) });
        }

        if (e.UnexpectedShutdowns >= 2)
            yield return F.Make("evt.unexpectedShutdown", "", Module, e.UnexpectedShutdowns >= 5 ? Severity.High : Severity.Medium, Confidence.Medium, "System log: Kernel-Power 41",
                new($"{e.UnexpectedShutdowns} כיבויים לא צפויים ב-{e.DaysCovered} ימים", $"{e.UnexpectedShutdowns} unexpected shutdowns in {e.DaysCovered} days"),
                new("המחשב כבה בלי כיבוי מסודר – הפסקת חשמל, לחיצה ארוכה על הכפתור, התחממות, ספק כוח/סוללה או קריסה.", "The PC turned off without a clean shutdown – power loss, long button press, overheating, PSU/battery or a crash."),
                new("בדוק התחממות, סוללה וספק כוח, וחפש מסכים כחולים באותם מועדים.", "Check temperatures, battery and power supply, and look for blue screens at the same times."), F.NoChangeRisk, new("זיהוי מקור הכיבויים.", "Identify the cause of shutdowns."));

        if (e.WheaErrors > 0)
            yield return F.Make("evt.whea", "", Module, Severity.High, Confidence.High, "System log: WHEA-Logger",
                new($"שגיאות חומרה (WHEA): {e.WheaErrors}", $"Hardware errors (WHEA): {e.WheaErrors}"),
                new("המעבד/זיכרון/PCIe דיווחו על שגיאות חומרה. נפוץ עם Overclock, התחממות או רכיב כושל.", "CPU/memory/PCIe reported hardware errors. Common with overclocking, overheating or a failing component."),
                new("בטל Overclock/XMP לבדיקה, בדוק טמפרטורות והרץ בדיקת זיכרון (mdsched).", "Disable overclock/XMP to test, check temperatures and run a memory test (mdsched)."), F.NoChangeRisk, new("יציבות.", "Stability."));

        if (e.DiskErrors > 0)
            yield return F.Make("evt.diskErrors", "", Module, Severity.High, Confidence.Medium, "System log: disk 7/51/153, Ntfs 55/98",
                new($"שגיאות דיסק ביומן המערכת: {e.DiskErrors}", $"Disk errors in the system log: {e.DiskErrors}"),
                new("Windows רשם שגיאות קריאה/כתיבה או השחתה במערכת הקבצים.", "Windows logged read/write errors or file-system corruption."),
                new("גבה את הקבצים, ואז הרץ CHKDSK במצב בדיקה ובדוק את נתוני SMART.", "Back up, then run CHKDSK in check mode and review SMART data."), F.NoChangeRisk, new("מניעת אובדן מידע.", "Prevents data loss."),
                FixProposal.Of("repair.chkdskScan", ("drive", "C")));

        foreach (var g in e.Crashes.GroupBy(c => c.Application, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() >= 3))
            yield return F.Make("evt.appCrash", g.Key.ToLowerInvariant(), Module, Severity.Medium, Confidence.High, "Application log: Application Error 1000",
                new($"התוכנה {g.Key} קרסה {g.Count()} פעמים", $"{g.Key} crashed {g.Count()} times"),
                new($"מודול תקול נפוץ: {g.GroupBy(x => x.Module).OrderByDescending(x => x.Count()).First().Key ?? "-"}.", $"Most common faulting module: {g.GroupBy(x => x.Module).OrderByDescending(x => x.Count()).First().Key ?? "-"}."),
                new("עדכן או התקן מחדש את התוכנה. אם המודול הוא רכיב Windows – הרץ SFC.", "Update or reinstall the program. If the module is a Windows component – run SFC."), F.NoChangeRisk, new("עבודה יציבה.", "Stable work."));

        foreach (var svc in e.CriticalServices.Where(x => x.ActualState != x.ExpectedState))
            yield return F.Make("evt.service", svc.Name, Module, Severity.Medium, Confidence.High, "Service Control Manager",
                new($"שירות חיוני אינו פועל: {svc.DisplayName}", $"Essential service not running: {svc.DisplayName}"),
                new($"מצב צפוי: {svc.ExpectedState}, בפועל: {svc.ActualState} (הפעלה: {svc.StartMode}).", $"Expected: {svc.ExpectedState}, actual: {svc.ActualState} (start: {svc.StartMode})."),
                new("הפעל מחדש את השירות. אם נכשל – בדוק את יומן האירועים.", "Restart the service. If it fails – check the event log."), new("פעולות תלויות ייקטעו לרגע.", "Dependent operations pause briefly."), new("החזרת פונקציונליות.", "Restores functionality."),
                FixProposal.Of("service.restart", ("name", svc.Name)));

        var noisy = e.CriticalAndErrors.Where(x => x.Level == "Critical" || x.Count >= 20).OrderByDescending(x => x.Count).Take(5).ToList();
        if (noisy.Count > 0)
            yield return F.Make("evt.noisy", "", Module, Severity.Info, Confidence.Medium, "Event logs System/Application (Error, Critical)",
                new($"אירועי שגיאה חוזרים ביומני Windows", "Recurring error events in Windows logs"),
                new(string.Join("; ", noisy.Select(x => $"{x.Source}/{x.EventId} ×{x.Count}")), string.Join("; ", noisy.Select(x => $"{x.Source}/{x.EventId} ×{x.Count}"))),
                new("רוב שגיאות היומן אינן מזיקות. עיין בפרטים במצב טכנאי וחפש התאמה לתקלות שהמשתמש מדווח עליהן.", "Most log errors are harmless. Review details in technician mode and correlate with user-reported symptoms."), F.NoChangeRisk, new("אבחון מדויק.", "Accurate diagnosis."));

        if (e.Minidumps.Count > 0 && e.BugChecks.Count == 0)
            yield return F.Make("evt.minidumps", "", Module, Severity.Low, Confidence.Medium, @"%SystemRoot%\Minidump",
                new($"נמצאו {e.Minidumps.Count} קובצי קריסה (Minidump)", $"{e.Minidumps.Count} crash dump files found"),
                new("קיימים קובצי Dump ממסכים כחולים קודמים שאינם מופיעים ביומן בתקופה שנבדקה.", "Dump files from earlier blue screens exist that aren't in the log for the checked period."),
                new("ניתן לנתח במצב PRO או עם WinDbg. ניתן לנקות אותם במסך 'אחסון'.", "Analyse in PRO mode or WinDbg. They can be cleaned on the Storage page."), F.NoChangeRisk, new("אבחון קריסות.", "Crash diagnosis."));
    }
}
