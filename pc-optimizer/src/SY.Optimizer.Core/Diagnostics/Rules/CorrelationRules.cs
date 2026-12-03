using SY.Optimizer.Core.Models;
using SY.Optimizer.Core.Snapshot;

namespace SY.Optimizer.Core.Diagnostics.Rules;

/// <summary>
/// Local "technician AI": cross-references hardware, software and log evidence to produce higher-level conclusions
/// and upgrade recommendations. Works fully offline; each conclusion states the evidence it combined.
/// </summary>
public sealed class CorrelationRules : IRuleSet
{
    public ModuleKind Module => ModuleKind.System;
    static readonly string[] DiskBugChecks = { "0x0000007A", "0x000000F4", "0x00000024", "0x00000154", "0x0000007B", "0x00000133" };
    static readonly string[] ThermalBugChecks = { "0x00000124", "0x00000101", "0x0000007F" };

    public IEnumerable<Finding> Evaluate(SystemSnapshot s, DateTimeOffset now)
    {
        var disks = s.Storage?.PhysicalDisks ?? new();
        var e = s.Events;
        var systemDiskHdd = disks.Any(d => d.MediaType == "HDD") && !disks.Any(d => d.MediaType == "SSD" || d.BusType == "NVMe");
        var diskRiskSignals = new List<string>();
        if (disks.Any(d => d.PredictFailure == true || d.HealthStatus is "Unhealthy" or "Warning")) diskRiskSignals.Add("SMART/Health");
        if (disks.Any(d => d.ReadErrorsUncorrected > 0)) diskRiskSignals.Add("ReliabilityCounters");
        if (e is { DiskErrors: > 0 }) diskRiskSignals.Add($"EventLog disk errors ×{e.DiskErrors}");
        if (e is not null && e.BugChecks.Any(b => DiskBugChecks.Contains(Normalize(b.Code)))) diskRiskSignals.Add("BugCheck (storage-related)");

        if (diskRiskSignals.Count >= 2)
        {
            var noBackup = s.Backup is { } b && b.FileHistoryConfigured != true && b.WindowsBackupConfigured != true;
            yield return F.Make("ai.diskFailing", "", ModuleKind.Hardware, Severity.Critical, Confidence.High, "Correlation: " + string.Join(" + ", diskRiskSignals),
                new("כמה סימנים מצביעים על כונן כושל", "Several signs point to a failing drive"),
                new($"שילוב של {diskRiskSignals.Count} מקורות עצמאיים ({string.Join(", ", diskRiskSignals)}) מחזק מאוד את החשד לכשל בכונן." + (noBackup ? " בנוסף לא זוהה גיבוי!" : ""),
                    $"{diskRiskSignals.Count} independent sources ({string.Join(", ", diskRiskSignals)}) strongly suggest a drive failure." + (noBackup ? " Also, no backup was detected!" : "")),
                new("עצור שימוש אינטנסיבי, גבה מיד את הקבצים החשובים לכונן חיצוני, והחלף את הכונן. אל תריץ תיקוני דיסק לפני הגיבוי.", "Stop heavy use, immediately back up important files to an external drive and replace the drive. Do not run disk repairs before backing up."),
                F.NoChangeRisk, new("מניעת אובדן מידע.", "Prevents data loss."));
        }

        var p = s.Performance;
        var busyDisk = p?.Disks.Any(d => d.ActiveTimePercent >= 70 || d.AvgResponseMs >= 30) == true;
        var slowBoot = s.Boot?.Records.Take(5).DefaultIfEmpty().Average(r => r?.BootDuration.TotalSeconds ?? 0) >= 60;
        if (systemDiskHdd)
            yield return F.Make("upgrade.ssd", "", ModuleKind.Hardware, busyDisk || slowBoot ? Severity.Medium : Severity.Low, Confidence.High,
                "Correlation: MSFT_PhysicalDisk.MediaType" + (busyDisk ? " + disk counters" : "") + (slowBoot ? " + boot time" : ""),
                new("המלצת שדרוג: החלפת דיסק קשיח (HDD) ב-SSD", "Upgrade recommendation: replace the HDD with an SSD"),
                new("מערכת ההפעלה מותקנת על דיסק מכני. זהו צוואר הבקבוק הנפוץ ביותר במחשבים ישנים." + (busyDisk ? " בזמן הסריקה הדיסק היה עמוס." : "") + (slowBoot ? " גם זמן האתחול ארוך." : ""),
                    "Windows runs on a mechanical hard drive – the most common bottleneck in older PCs." + (busyDisk ? " The disk was busy during the scan." : "") + (slowBoot ? " Boot time is long as well." : "")),
                new("שדרוג ל-SSD (SATA או NVMe לפי תמיכת הלוח) עם העברת מערכת – שיפור של פי כמה בזמני אתחול ופתיחת תוכנות.", "Upgrade to an SSD (SATA or NVMe depending on the board) with system migration – several times faster boot and app launch."),
                F.NoChangeRisk, new("שיפור הביצועים המשמעותי ביותר האפשרי.", "The biggest possible performance improvement."));

        if (p is { TotalMemoryBytes: > 0 } && p.TotalMemoryBytes < 15UL * 1024 * 1024 * 1024 && p.MemoryUsedPercent >= 75)
        {
            var hw = s.Hardware;
            var freeSlots = hw?.MemorySlotsTotal is int total ? total - hw.Memory.Count : (int?)null;
            yield return F.Make("upgrade.ram", "", ModuleKind.Hardware, Severity.Medium, Confidence.Medium, "Correlation: installed RAM + measured usage" + (freeSlots is not null ? " + memory slots" : ""),
                new("המלצת שדרוג: הוספת זיכרון RAM", "Upgrade recommendation: add RAM"),
                new($"מותקנים {Diagnostics.Fmt.Bytes(p.TotalMemoryBytes)} ובזמן הסריקה נוצלו {Diagnostics.Fmt.Pct(p.MemoryUsedPercent)}." + (freeSlots is > 0 ? $" יש {freeSlots} חריצים פנויים." : freeSlots == 0 ? " כל החריצים תפוסים – השדרוג יחייב החלפת מודולים." : " מספר החריצים הפנויים לא זמין (ייתכן זיכרון מולחם בנייד)."),
                    $"{Diagnostics.Fmt.Bytes(p.TotalMemoryBytes)} installed and {Diagnostics.Fmt.Pct(p.MemoryUsedPercent)} used during the scan." + (freeSlots is > 0 ? $" {freeSlots} slot(s) free." : freeSlots == 0 ? " All slots are used – upgrading means replacing modules." : " Free slot count unavailable (laptops may have soldered RAM).")),
                new($"שדרוג ל-16GB לפחות. התאם סוג ומהירות: {hw?.Memory.FirstOrDefault()?.PartNumber ?? "בדוק את המודול הקיים"}.", $"Upgrade to at least 16GB. Match type and speed: {hw?.Memory.FirstOrDefault()?.PartNumber ?? "check the existing module"}."),
                F.NoChangeRisk, new("ריבוי משימות חלק יותר.", "Smoother multitasking."));
        }

        var hot = s.Hardware?.Temperatures.Any(t => t.Celsius >= 85) == true;
        var thermalCrash = e is not null && e.BugChecks.Any(b => ThermalBugChecks.Contains(Normalize(b.Code)));
        if ((hot && (e?.WheaErrors > 0 || e?.UnexpectedShutdowns > 0)) || (thermalCrash && e?.WheaErrors > 0))
            yield return F.Make("ai.thermal", "", ModuleKind.Hardware, Severity.High, Confidence.Medium, "Correlation: temperature sensors + WHEA / Kernel-Power / BugCheck",
                new("חשד להתחממות יתר שגורמת לקריסות", "Suspected overheating causing crashes"),
                new("טמפרטורות גבוהות מופיעות יחד עם שגיאות חומרה או כיבויים לא צפויים.", "High temperatures coincide with hardware errors or unexpected shutdowns."),
                new("ניקוי אבק, בדיקת מאווררים והחלפת משחה טרמית אצל טכנאי.", "Dust cleaning, fan check and thermal paste replacement by a technician."), F.NoChangeRisk, new("יציבות ומניעת נזק לרכיבים.", "Stability and preventing component damage."));

        var bat = s.Hardware?.Battery;
        if (bat is { Present: true, HealthPercent: < 60 } && e is { UnexpectedShutdowns: >= 2 })
            yield return F.Make("ai.batteryShutdowns", "", ModuleKind.Hardware, Severity.High, Confidence.Medium, "Correlation: battery capacity + Kernel-Power 41",
                new("סוללה שחוקה כנראה גורמת לכיבויים פתאומיים", "A worn battery likely causes sudden shutdowns"),
                new($"בריאות הסוללה {Diagnostics.Fmt.Pct(bat.HealthPercent!.Value)} ונרשמו {e.UnexpectedShutdowns} כיבויים לא צפויים.", $"Battery health is {Diagnostics.Fmt.Pct(bat.HealthPercent!.Value)} and {e.UnexpectedShutdowns} unexpected shutdowns were logged."),
                new("החלף סוללה. עד אז עבוד מחובר לחשמל.", "Replace the battery. Until then, stay on AC power."), F.NoChangeRisk, new("עבודה רציפה.", "Uninterrupted work."));

        var vol = s.Storage?.Volumes.FirstOrDefault(v => v.IsSystem);
        if (vol is { TotalBytes: > 0 } && vol.TotalBytes < 140UL * 1024 * 1024 * 1024 && vol.FreePercent < 25)
            yield return F.Make("upgrade.storage", "", ModuleKind.Hardware, Severity.Low, Confidence.Medium, "Correlation: system volume size + free space",
                new("המלצת שדרוג: כונן מערכת גדול יותר", "Upgrade recommendation: larger system drive"),
                new($"כונן המערכת בנפח {Diagnostics.Fmt.Bytes(vol.TotalBytes)} בלבד וכמעט מלא. עדכוני Windows דורשים מקום פנוי רב.", $"The system drive is only {Diagnostics.Fmt.Bytes(vol.TotalBytes)} and nearly full. Windows updates need plenty of free space."),
                new("שדרוג ל-SSD של 500GB לפחות.", "Upgrade to an SSD of at least 500GB."), F.NoChangeRisk, new("מקום לעדכונים ולקבצים.", "Room for updates and files."));
    }

    static string Normalize(string code) => Knowledge.BugCheckCodes.TryParse(code, out var v) ? $"0x{v:X8}" : code;
}
