using SY.Optimizer.Core.Models;
using SY.Optimizer.Core.Snapshot;

namespace SY.Optimizer.Core.Diagnostics.Rules;

public sealed class BackupRules : IRuleSet
{
    public ModuleKind Module => ModuleKind.Backup;

    public IEnumerable<Finding> Evaluate(SystemSnapshot s, DateTimeOffset now)
    {
        var b = s.Backup;
        if (b is null) yield break;
        var fh = b.FileHistoryConfigured == true;
        var wb = b.WindowsBackupConfigured == true;
        var kfm = b.OneDrive.Any(o => o.KnownFolderBackup);
        var realBackup = fh || wb;

        if (!realBackup && !kfm)
            yield return F.Make("backup.none", "", Module, Severity.High, Confidence.Medium, "File History config, Windows Backup registry, OneDrive accounts",
                new("לא זוהה גיבוי לקבצים האישיים", "No backup of personal files detected"),
                new("לא נמצא היסטוריית קבצים, גיבוי Windows או גיבוי תיקיות ל-OneDrive. אם הדיסק יתקלקל או תהיה מתקפת כופרה – הקבצים עלולים לאבוד. ייתכן שקיים גיבוי בתוכנה אחרת שלא זוהתה.", "No File History, Windows Backup or OneDrive folder backup found. If the disk fails or ransomware strikes, files may be lost. A backup in other software may exist undetected."),
                new("הגדר גיבוי לכונן חיצוני (היסטוריית קבצים) ובנוסף גיבוי בענן. כלל 3-2-1: שלושה עותקים, שני סוגי מדיה, אחד מחוץ לבית.", "Set up backup to an external drive (File History) plus cloud backup. 3-2-1 rule: three copies, two media, one off-site."),
                F.NoChangeRisk, new("הגנה מאובדן מידע.", "Protection against data loss."));
        else if (!realBackup && kfm)
            yield return F.Make("backup.syncOnly", "", Module, Severity.Medium, Confidence.Medium, "OneDrive registry + User Shell Folders",
                new("קיים סנכרון OneDrive בלבד – זה אינו גיבוי מלא", "Only OneDrive sync – this is not a full backup"),
                new("סנכרון משכפל גם מחיקות והצפנת כופרה לענן. OneDrive שומר היסטוריית גרסאות וסל מיחזור לזמן מוגבל, אבל אינו תחליף לגיבוי עצמאי.", "Sync also replicates deletions and ransomware encryption to the cloud. OneDrive keeps version history and a recycle bin for a limited time, but it is no substitute for an independent backup."),
                new("הוסף גיבוי לכונן חיצוני (היסטוריית קבצים) לקבצים החשובים.", "Add an external-drive backup (File History) for important files."), F.NoChangeRisk, new("שכבת הגנה נוספת.", "An extra layer of protection."));

        if (fh && b.FileHistoryLastBackup is { } last && (now.DateTime - last).TotalDays > 14)
            yield return F.Make("backup.fileHistory.stale", "", Module, Severity.Medium, Confidence.Medium, "File History configuration",
                new("היסטוריית הקבצים לא גיבתה לאחרונה", "File History has not backed up recently"),
                new($"הגיבוי האחרון שאומת: {Fmt.Date(last)}. ייתכן שהכונן החיצוני לא חובר.", $"Last verified backup: {Fmt.Date(last)}. The external drive may not have been connected."),
                new("חבר את כונן הגיבוי והפעל 'גבה עכשיו'.", "Connect the backup drive and run 'Back up now'."), F.NoChangeRisk, new("גיבוי עדכני.", "Up-to-date backup."));
        else if (fh && b.FileHistoryLastBackup is null)
            s.Gap(Module, "File History last backup", "מועד הגיבוי האחרון של היסטוריית הקבצים לא ניתן לאימות", "File History last backup time could not be verified");

        if (b.SystemRestoreEnabled == false)
            yield return F.Make("backup.restore.disabled", "", Module, Severity.Medium, Confidence.High, "WMI root\\default SystemRestore / registry",
                new("הגנת המערכת (נקודות שחזור) כבויה", "System Protection (restore points) is off"),
                new("ללא נקודות שחזור לא ניתן לבטל בקלות עדכון או מנהל התקן שגרמו לתקלה. נקודת שחזור אינה גיבוי לקבצים אישיים.", "Without restore points you cannot easily roll back an update or driver that caused a problem. A restore point is not a backup of personal files."),
                new("הפעל הגנת מערכת בכונן C.", "Enable System Protection on drive C."),
                new("שימוש בחלק קטן מהדיסק.", "Uses a small share of disk."), new("אפשרות שחזור לאחר תקלה.", "Recovery option after a fault."),
                FixProposal.Of("restore.enableProtection", ("drive", "C")));
        else if (b.SystemRestoreEnabled == true)
        {
            var newest = b.RestorePoints.OrderByDescending(r => r.Created).FirstOrDefault();
            if (newest is null || (now.DateTime - newest.Created).TotalDays > 30)
                yield return F.Make("backup.restore.old", "", Module, Severity.Low, Confidence.High, "WMI root\\default SystemRestore",
                    new("אין נקודת שחזור עדכנית", "No recent restore point"),
                    new(newest is null ? "לא נמצאו נקודות שחזור." : $"נקודת השחזור האחרונה מ-{Fmt.Date(newest.Created)}.", newest is null ? "No restore points found." : $"The latest restore point is from {Fmt.Date(newest.Created)}."),
                    new("צור נקודת שחזור עכשיו (התוכנה יוצרת אחת אוטומטית לפני תיקונים משמעותיים).", "Create a restore point now (the tool also creates one automatically before significant fixes)."),
                    F.NoChangeRisk, new("נקודת חזרה בטוחה.", "A safe rollback point."), FixProposal.Of("restorepoint.create"));
        }
        else if (b.SystemRestoreEnabled is null)
            s.Gap(Module, "System Restore", "מצב נקודות השחזור דורש הרשאות מנהל", "Restore point status requires administrator rights");
    }
}
