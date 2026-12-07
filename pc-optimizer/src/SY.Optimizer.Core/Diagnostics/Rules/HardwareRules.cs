using SY.Optimizer.Core.Models;
using SY.Optimizer.Core.Snapshot;

namespace SY.Optimizer.Core.Diagnostics.Rules;

public sealed class HardwareRules : IRuleSet
{
    public ModuleKind Module => ModuleKind.Hardware;

    public IEnumerable<Finding> Evaluate(SystemSnapshot s, DateTimeOffset now)
    {
        foreach (var d in s.Storage?.PhysicalDisks ?? new())
        {
            var name = string.IsNullOrWhiteSpace(d.Model) ? d.DeviceId : d.Model;
            if (d.PredictFailure == true || string.Equals(d.HealthStatus, "Unhealthy", StringComparison.OrdinalIgnoreCase))
                yield return F.Make("hw.disk.failing", d.DeviceId, Module, Severity.Critical, Confidence.High, "SMART (MSStorageDriver_FailurePredictStatus) / MSFT_PhysicalDisk.HealthStatus",
                    new($"הכונן {name} מדווח על כשל צפוי", $"Drive {name} reports predicted failure"),
                    new("מנגנון הניטור העצמי של הכונן (SMART) מתריע שהכונן עלול להתקלקל בקרוב.", "The drive's self-monitoring (SMART) warns it may fail soon."),
                    new("גבה מיד את כל הקבצים החשובים והחלף את הכונן. אל תריץ CHKDSK /F לפני גיבוי.", "Back up all important files immediately and replace the drive. Do not run CHKDSK /F before backing up."),
                    F.NoChangeRisk, new("מניעת אובדן מידע.", "Prevents data loss."), evidence: new[] { ("health", d.HealthStatus ?? "-"), ("predictFailure", d.PredictFailure?.ToString() ?? "-") });
            else if (string.Equals(d.HealthStatus, "Warning", StringComparison.OrdinalIgnoreCase))
                yield return F.Make("hw.disk.warning", d.DeviceId, Module, Severity.High, Confidence.High, "MSFT_PhysicalDisk.HealthStatus",
                    new($"אזהרת תקינות בכונן {name}", $"Health warning on drive {name}"),
                    new("Windows מסמן את הכונן במצב 'אזהרה' (למשל שחיקה גבוהה או שגיאות).", "Windows marks the drive as 'Warning' (e.g. high wear or errors)."),
                    new("גבה את הנתונים ותכנן החלפת כונן.", "Back up your data and plan a drive replacement."), F.NoChangeRisk, new("מניעת אובדן מידע.", "Prevents data loss."));

            if (d.WearPercent is >= 60)
                yield return F.Make("hw.disk.wear", d.DeviceId, Module, d.WearPercent >= 85 ? Severity.High : Severity.Medium, Confidence.High, "MSFT_StorageReliabilityCounter.Wear",
                    new($"שחיקת SSD גבוהה: {d.WearPercent}%", $"High SSD wear: {d.WearPercent}%"),
                    new($"הכונן {name} ניצל {d.WearPercent}% מאורך חיי הכתיבה שלו לפי היצרן.", $"Drive {name} has used {d.WearPercent}% of its rated write endurance."),
                    new("גבה באופן קבוע ותכנן החלפה.", "Back up regularly and plan replacement."), F.NoChangeRisk, new("תכנון מוקדם.", "Early planning."));

            if (d.TemperatureC is >= 60)
                yield return F.Make("hw.disk.temp", d.DeviceId, Module, d.TemperatureC >= 70 ? Severity.High : Severity.Medium, Confidence.High, "MSFT_StorageReliabilityCounter.Temperature",
                    new($"טמפרטורת כונן גבוהה: {d.TemperatureC}°C", $"High drive temperature: {d.TemperatureC}°C"),
                    new("טמפרטורה גבוהה מקצרת את חיי הכונן וגורמת להאטה (Thermal throttling).", "High temperature shortens drive life and causes throttling."),
                    new("בדוק אוורור, ניקוי אבק ומיקום הכונן. ב-NVMe שקול צלע קירור.", "Check airflow, dust and drive placement. For NVMe consider a heatsink."), F.NoChangeRisk, new("אריכות חיים וביצועים.", "Longevity and performance."));

            if (d.ReadErrorsUncorrected is > 0 || d.WriteErrorsUncorrected is > 0)
                yield return F.Make("hw.disk.errors", d.DeviceId, Module, Severity.High, Confidence.High, "MSFT_StorageReliabilityCounter",
                    new($"שגיאות קריאה/כתיבה בכונן {name}", $"Read/write errors on drive {name}"),
                    new($"נרשמו שגיאות שלא תוקנו (קריאה: {d.ReadErrorsUncorrected ?? 0}, כתיבה: {d.WriteErrorsUncorrected ?? 0}).", $"Uncorrected errors recorded (read: {d.ReadErrorsUncorrected ?? 0}, write: {d.WriteErrorsUncorrected ?? 0})."),
                    new("גבה מיד ובדוק כבלים/חיבור. אם השגיאות נמשכות – החלף כונן.", "Back up now and check cables/connection. If errors continue – replace the drive."), F.NoChangeRisk, new("מניעת אובדן מידע.", "Prevents data loss."));
        }
        var hw = s.Hardware;
        if (hw is null) yield break;

        if (hw.Battery is { Present: true } bat)
        {
            if (bat.HealthPercent is { } health && health < 70)
                yield return F.Make("hw.battery.wear", "", Module, health < 50 ? Severity.High : Severity.Medium, Confidence.High, bat.Source,
                    new($"בריאות סוללה נמוכה: {Fmt.Pct(health)}", $"Low battery health: {Fmt.Pct(health)}"),
                    new($"הקיבולת המלאה כיום {bat.FullChargeCapacityMWh:N0} mWh לעומת {bat.DesignCapacityMWh:N0} mWh מקורית.", $"Full charge capacity is {bat.FullChargeCapacityMWh:N0} mWh versus {bat.DesignCapacityMWh:N0} mWh design."),
                    new("שקול החלפת סוללה. סוללה שחוקה עלולה לגרום לכיבויים פתאומיים והאטת מעבד.", "Consider replacing the battery. A worn battery can cause sudden shutdowns and CPU throttling."),
                    F.NoChangeRisk, new("זמן עבודה ויציבות.", "Runtime and stability."), evidence: new[] { ("design", $"{bat.DesignCapacityMWh}"), ("full", $"{bat.FullChargeCapacityMWh}"), ("cycles", bat.CycleCount?.ToString() ?? "-") });
            if (bat.CycleCount is >= 800)
                yield return F.Make("hw.battery.cycles", "", Module, Severity.Low, Confidence.High, bat.Source,
                    new($"מחזורי טעינה רבים: {bat.CycleCount}", $"High charge cycle count: {bat.CycleCount}"),
                    new("רוב סוללות הליתיום מתוכננות ל-300–1000 מחזורים.", "Most lithium batteries are rated for 300–1000 cycles."),
                    new("עקוב אחר בריאות הסוללה.", "Monitor battery health."), F.NoChangeRisk, new("תכנון החלפה.", "Replacement planning."));
            if (bat.HealthPercent is null)
                s.Gap(Module, "Battery capacity", "קיבולת הסוללה המקורית/הנוכחית לא זמינה מהיצרן", "Design/current battery capacity not exposed by the manufacturer");
        }

        foreach (var t in hw.Temperatures.Where(t => t.Celsius >= 80))
            yield return F.Make("hw.temp.high", t.Sensor, Module, t.Celsius >= 90 ? Severity.High : Severity.Medium, Confidence.Medium, t.Source,
                new($"טמפרטורה גבוהה: {Fmt.Num(t.Celsius)}°C ({t.Sensor})", $"High temperature: {Fmt.Num(t.Celsius)}°C ({t.Sensor})"),
                new("חיישן ACPI מדווח טמפרטורה גבוהה. התחממות גורמת להאטה, כיבויים וקיצור חיי רכיבים. חיישני ACPI אינם תמיד מדויקים.", "An ACPI sensor reports high temperature. Overheating causes throttling, shutdowns and shorter component life. ACPI sensors are not always accurate."),
                new("נקה אבק מהמאוורר ומפתחי האוורור, ודא שהמחשב לא על משטח רך. בנייד ישן – החלפת משחה טרמית אצל טכנאי.", "Clean dust from fans and vents and keep the PC off soft surfaces. On older laptops – thermal paste replacement by a technician."),
                F.NoChangeRisk, new("יציבות וביצועים.", "Stability and performance."));
        if (hw.Temperatures.Count == 0)
            s.Gap(Module, "Temperatures", "חיישני טמפרטורה אינם נגישים דרך Windows במחשב זה", "Temperature sensors are not exposed through Windows on this PC");

        foreach (var dev in hw.ProblemDevices)
        {
            var missingDriver = dev.ErrorCode is 28 or 1 or 18;
            yield return F.Make(missingDriver ? "hw.driver.missing" : "hw.device.error", dev.DeviceId ?? dev.Name, Module, Severity.Medium, Confidence.High, "WMI Win32_PnPEntity.ConfigManagerErrorCode",
                new(missingDriver ? $"חסר מנהל התקן: {dev.Name}" : $"תקלה בהתקן: {dev.Name} (קוד {dev.ErrorCode})", missingDriver ? $"Missing driver: {dev.Name}" : $"Device problem: {dev.Name} (code {dev.ErrorCode})"),
                new(missingDriver ? "ההתקן מזוהה אך אין לו מנהל התקן מתאים, ולכן אינו פועל." : "מנהל ההתקנים מדווח על שגיאה בהתקן.", missingDriver ? "The device is detected but has no suitable driver, so it does not work." : "Device Manager reports an error on this device."),
                new("התקן מנהל התקן מאתר יצרן המחשב או דרך Windows Update (עדכונים אופציונליים). הימנע מתוכנות 'עדכון מנהלי התקן' של צד שלישי.", "Install the driver from the PC maker's site or Windows Update (optional updates). Avoid third-party 'driver updater' tools."),
                F.NoChangeRisk, new("הפעלת ההתקן.", "Gets the device working."), evidence: new[] { ("deviceId", dev.DeviceId ?? "-"), ("code", dev.ErrorCode?.ToString() ?? "-") });
        }

        if (hw.BiosDate is { } bd && (now.DateTime - bd).TotalDays > 5 * 365)
            yield return F.Make("hw.bios.old", "", Module, Severity.Info, Confidence.High, "WMI Win32_BIOS.ReleaseDate",
                new("גרסת BIOS/UEFI ישנה", "Old BIOS/UEFI version"),
                new($"גרסת הקושחה {hw.BiosVersion} מתאריך {Fmt.Date(bd)}. עדכוני BIOS כוללים לעיתים תיקוני אבטחה ויציבות.", $"Firmware {hw.BiosVersion} dated {Fmt.Date(bd)}. BIOS updates sometimes include security and stability fixes."),
                new("בדוק באתר היצרן אם קיים עדכון. עדכון BIOS נעשה רק עם מטען מחובר ובזהירות.", "Check the maker's site for an update. Update BIOS only on AC power and with care."),
                new("כשל בעדכון BIOS עלול להשבית את המחשב.", "A failed BIOS update can brick the PC."), new("יציבות ואבטחה.", "Stability and security."));

        foreach (var g in hw.Gpus.Where(g => g.DriverDate is { } dd && (now.DateTime - dd).TotalDays > 2 * 365))
            yield return F.Make("hw.gpu.driverOld", g.Name, Module, Severity.Low, Confidence.Medium, "WMI Win32_VideoController.DriverDate",
                new($"מנהל התקן גרפי ישן: {g.Name}", $"Old graphics driver: {g.Name}"),
                new($"גרסה {g.DriverVersion} מתאריך {Fmt.Date(g.DriverDate!.Value)}.", $"Version {g.DriverVersion} dated {Fmt.Date(g.DriverDate!.Value)}."),
                new("עדכן מאתר יצרן המחשב או יצרן הכרטיס (Intel/AMD/NVIDIA).", "Update from the PC maker or GPU vendor (Intel/AMD/NVIDIA)."), F.NoChangeRisk, new("יציבות תצוגה וביצועים.", "Display stability and performance."));
    }
}
