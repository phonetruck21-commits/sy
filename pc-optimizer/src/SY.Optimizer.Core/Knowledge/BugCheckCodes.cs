using SY.Optimizer.Core.Models;

namespace SY.Optimizer.Core.Knowledge;

/// <summary>Common Windows stop codes (BSOD) with likely causes. Based on Microsoft bug check reference.</summary>
public static class BugCheckCodes
{
    static readonly Dictionary<uint, (string Name, Bi Cause)> Map = new()
    {
        [0x0000000A] = ("IRQL_NOT_LESS_OR_EQUAL", new("מנהל התקן ניגש לזיכרון באופן שגוי – לרוב מנהל התקן פגום או RAM תקול.", "A driver accessed memory improperly – usually a faulty driver or RAM.")),
        [0x0000001A] = ("MEMORY_MANAGEMENT", new("שגיאת ניהול זיכרון – חשד ל-RAM תקול או מנהל התקן.", "Memory management error – suspect faulty RAM or a driver.")),
        [0x0000001E] = ("KMODE_EXCEPTION_NOT_HANDLED", new("חריגה במנהל התקן במצב ליבה.", "Unhandled kernel-mode exception in a driver.")),
        [0x00000024] = ("NTFS_FILE_SYSTEM", new("בעיה במערכת הקבצים NTFS – בדוק דיסק (CHKDSK) ומצב SMART.", "NTFS file system problem – check disk (CHKDSK) and SMART status.")),
        [0x0000003B] = ("SYSTEM_SERVICE_EXCEPTION", new("חריגה בשירות מערכת – לרוב מנהל התקן גרפי או אנטי-וירוס צד שלישי.", "System service exception – often a graphics driver or third-party antivirus.")),
        [0x0000003D] = ("INTERRUPT_EXCEPTION_NOT_HANDLED", new("חריגת פסיקה – מנהל התקן חומרה.", "Interrupt exception – hardware driver.")),
        [0x00000050] = ("PAGE_FAULT_IN_NONPAGED_AREA", new("גישה לזיכרון לא חוקי – RAM, מנהל התקן או אנטי-וירוס.", "Invalid memory reference – RAM, driver or antivirus.")),
        [0x0000007A] = ("KERNEL_DATA_INPAGE_ERROR", new("כשל בקריאת נתונים מהדיסק – חשד חזק לכונן תקול או כבל.", "Failed to read data from disk – strong suspicion of a failing drive or cable.")),
        [0x0000007B] = ("INACCESSIBLE_BOOT_DEVICE", new("Windows לא מצליח לגשת לכונן האתחול – מצב SATA/RAID, כונן תקול או מנהל התקן אחסון.", "Windows cannot access the boot drive – SATA/RAID mode, failing drive or storage driver.")),
        [0x0000007E] = ("SYSTEM_THREAD_EXCEPTION_NOT_HANDLED", new("חריגה בתהליכון מערכת – מנהל התקן.", "System thread exception – driver.")),
        [0x0000007F] = ("UNEXPECTED_KERNEL_MODE_TRAP", new("שגיאת חומרה או התחממות יתר.", "Hardware fault or overheating.")),
        [0x0000009F] = ("DRIVER_POWER_STATE_FAILURE", new("מנהל התקן לא הגיב במעבר מצב צריכת חשמל (שינה/התעוררות).", "A driver failed during a power transition (sleep/wake).")),
        [0x000000C2] = ("BAD_POOL_CALLER", new("מנהל התקן ביצע פעולת זיכרון לא חוקית.", "A driver made an invalid pool request.")),
        [0x000000C5] = ("DRIVER_CORRUPTED_EXPOOL", new("מנהל התקן השחית זיכרון.", "A driver corrupted pool memory.")),
        [0x000000D1] = ("DRIVER_IRQL_NOT_LESS_OR_EQUAL", new("מנהל התקן (לרוב רשת/Wi-Fi) ניגש לזיכרון שגוי.", "A driver (often network/Wi-Fi) accessed invalid memory.")),
        [0x000000EF] = ("CRITICAL_PROCESS_DIED", new("תהליך מערכת קריטי קרס – קובצי מערכת פגומים או דיסק.", "A critical system process died – corrupted system files or disk.")),
        [0x000000F4] = ("CRITICAL_OBJECT_TERMINATION", new("תהליך קריטי הסתיים – לעיתים קרובות בעיית דיסק.", "Critical process terminated – often a disk problem.")),
        [0x00000101] = ("CLOCK_WATCHDOG_TIMEOUT", new("ליבת מעבד לא הגיבה – מעבד, BIOS או התחממות.", "A CPU core stopped responding – CPU, BIOS or overheating.")),
        [0x00000109] = ("CRITICAL_STRUCTURE_CORRUPTION", new("השחתת מבני ליבה – מנהל התקן או RAM.", "Kernel structure corruption – driver or RAM.")),
        [0x00000116] = ("VIDEO_TDR_FAILURE", new("כרטיס המסך לא התאושש – מנהל התקן גרפי או התחממות GPU.", "Graphics card failed to recover – graphics driver or GPU overheating.")),
        [0x00000117] = ("VIDEO_TDR_TIMEOUT_DETECTED", new("כרטיס המסך הפסיק להגיב.", "Graphics card stopped responding.")),
        [0x00000124] = ("WHEA_UNCORRECTABLE_ERROR", new("שגיאת חומרה שלא ניתנת לתיקון – מעבד, זיכרון, מתח או התחממות.", "Uncorrectable hardware error – CPU, memory, power or overheating.")),
        [0x00000133] = ("DPC_WATCHDOG_VIOLATION", new("מנהל התקן (לרוב אחסון/SSD) לא הגיב בזמן – עדכן קושחה ומנהלי התקנים.", "A driver (often storage/SSD) did not respond in time – update firmware and drivers.")),
        [0x00000139] = ("KERNEL_SECURITY_CHECK_FAILURE", new("בדיקת אבטחת ליבה נכשלה – מנהל התקן או השחתת זיכרון.", "Kernel security check failure – driver or memory corruption.")),
        [0x0000013A] = ("KERNEL_MODE_HEAP_CORRUPTION", new("השחתת זיכרון ליבה – מנהל התקן.", "Kernel heap corruption – driver.")),
        [0x00000154] = ("UNEXPECTED_STORE_EXCEPTION", new("חריגה במנגנון הזיכרון – לרוב דיסק או מנהל התקן אחסון.", "Store exception – usually disk or storage driver.")),
        [0x000001CA] = ("SYNTHETIC_WATCHDOG_TIMEOUT", new("המערכת לא הגיבה זמן רב.", "System unresponsive for a long time.")),
        [0x00000019] = ("BAD_POOL_HEADER", new("השחתת זיכרון – מנהל התקן או RAM.", "Pool corruption – driver or RAM.")),
        [0x0000004E] = ("PFN_LIST_CORRUPT", new("השחתת טבלת זיכרון – לרוב RAM תקול.", "Memory list corruption – often faulty RAM.")),
        [0x000000BE] = ("ATTEMPTED_WRITE_TO_READONLY_MEMORY", new("מנהל התקן ניסה לכתוב לזיכרון לקריאה בלבד.", "A driver wrote to read-only memory.")),
        [0x000000FC] = ("ATTEMPTED_EXECUTE_OF_NOEXECUTE_MEMORY", new("ניסיון הרצה מזיכרון מוגן – מנהל התקן.", "Attempt to execute non-executable memory – driver.")),
    };

    public static bool TryParse(string code, out uint value)
    {
        code = code.Trim();
        if (code.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) code = code[2..];
        return uint.TryParse(code, System.Globalization.NumberStyles.HexNumber, null, out value);
    }

    public static (string Name, Bi Cause) Describe(string code)
    {
        if (TryParse(code, out var v) && Map.TryGetValue(v, out var d)) return d;
        return ("UNKNOWN", new("קוד עצירה שאינו במאגר המקומי – נדרש ניתוח קובץ Dump.", "Stop code not in the local database – dump analysis required."));
    }
}
