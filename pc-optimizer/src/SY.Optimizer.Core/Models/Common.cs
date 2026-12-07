namespace SY.Optimizer.Core.Models;

/// <summary>UI / report language.</summary>
public enum Lang { He, En }

/// <summary>Bilingual text. Hebrew is the primary product language.</summary>
public sealed record Bi(string He, string En)
{
    public string Get(Lang lang) => lang == Lang.He ? He : En;
    public static Bi Same(string text) => new(text, text);
    public override string ToString() => He;
}

public enum Severity { Info = 0, Low = 1, Medium = 2, High = 3, Critical = 4 }

public enum Confidence { Low = 0, Medium = 1, High = 2 }

public enum ModuleKind { System, Performance, Startup, Storage, Software, Security, Backup, Hardware, Repair, Network }

public enum ScanMode { Quick, Deep, Pro }

public enum Reversibility { Reversible, PartiallyReversible, Irreversible, NotApplicable }

public enum RebootNeed { No, Maybe, Yes }

public static class Labels
{
    public static Bi Of(Severity s) => s switch
    {
        Severity.Critical => new("קריטי", "Critical"),
        Severity.High => new("גבוה", "High"),
        Severity.Medium => new("בינוני", "Medium"),
        Severity.Low => new("נמוך", "Low"),
        _ => new("מידע", "Info"),
    };

    public static Bi Of(Confidence c) => c switch
    {
        Confidence.High => new("ודאות גבוהה", "High confidence"),
        Confidence.Medium => new("ודאות בינונית", "Medium confidence"),
        _ => new("ודאות נמוכה", "Low confidence"),
    };

    public static Bi Of(ModuleKind m) => m switch
    {
        ModuleKind.System => new("מערכת", "System"),
        ModuleKind.Performance => new("ביצועים", "Performance"),
        ModuleKind.Startup => new("הפעלה", "Startup"),
        ModuleKind.Storage => new("אחסון", "Storage"),
        ModuleKind.Software => new("תוכנות", "Software"),
        ModuleKind.Security => new("אבטחה", "Security"),
        ModuleKind.Backup => new("גיבוי ושחזור", "Backup & recovery"),
        ModuleKind.Hardware => new("חומרה", "Hardware"),
        ModuleKind.Repair => new("תיקון Windows", "Windows repair"),
        ModuleKind.Network => new("רשת", "Network"),
        _ => Bi.Same(m.ToString()),
    };

    public static Bi Of(ScanMode m) => m switch
    {
        ScanMode.Quick => new("מצב מהיר", "Quick mode"),
        ScanMode.Deep => new("מצב עמוק", "Deep mode"),
        _ => new("מצב טכנאי PRO", "Technician PRO mode"),
    };

    public static Bi Of(Reversibility r) => r switch
    {
        Reversibility.Reversible => new("הפיך", "Reversible"),
        Reversibility.PartiallyReversible => new("הפיך חלקית", "Partially reversible"),
        Reversibility.Irreversible => new("לא הפיך", "Irreversible"),
        _ => new("לא רלוונטי", "N/A"),
    };

    public static Bi Of(RebootNeed r) => r switch
    {
        RebootNeed.Yes => new("נדרש אתחול", "Reboot required"),
        RebootNeed.Maybe => new("ייתכן שיידרש אתחול", "Reboot may be required"),
        _ => new("לא נדרש אתחול", "No reboot"),
    };

    public static readonly Bi NotAvailable = new("נתון לא זמין", "Data not available");
}
