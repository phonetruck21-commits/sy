using SY.Optimizer.Core.Knowledge;
using SY.Optimizer.Core.Models;
using SY.Optimizer.Core.Snapshot;

namespace SY.Optimizer.Core.Diagnostics.Rules;

public sealed class PerformanceRules : IRuleSet
{
    public ModuleKind Module => ModuleKind.Performance;
    const ulong GB = 1024UL * 1024 * 1024;

    public IEnumerable<Finding> Evaluate(SystemSnapshot s, DateTimeOffset now)
    {
        var p = s.Performance;
        if (p is null) yield break;
        var src = $"Performance Counters, {p.SampleSeconds}s sample";

        if (p.CpuAverage >= 60)
        {
            var sev = p.CpuAverage >= 85 ? Severity.High : Severity.Medium;
            var top = p.TopProcesses.OrderByDescending(x => x.CpuPercent).Take(3).Select(x => $"{x.Name} ({Fmt.Pct(x.CpuPercent)})");
            yield return F.Make("perf.cpu.sustained", "", Module, sev, Confidence.Medium, src,
                new("עומס מעבד גבוה לאורך זמן", "Sustained high CPU usage"),
                new($"ממוצע עומס המעבד בזמן הדגימה היה {Fmt.Pct(p.CpuAverage)} (שיא {Fmt.Pct(p.CpuPeak)}). עומס גבוה לבדו אינו הוכחה לתקלה – ייתכן שמתבצעת עבודה לגיטימית כמו עדכון או סריקה.", $"Average CPU during the sample was {Fmt.Pct(p.CpuAverage)} (peak {Fmt.Pct(p.CpuPeak)}). High usage alone does not prove a fault – legitimate work such as updates or scans may be running."),
                new($"בדוק את התהליכים המובילים: {string.Join(", ", top)}. הרץ סריקה חוזרת כשהמחשב במנוחה.", $"Review the top processes: {string.Join(", ", top)}. Re-scan when the PC is idle."),
                F.NoChangeRisk, new("זיהוי מקור האיטיות.", "Identify the source of slowness."),
                evidence: new[] { ("avg", Fmt.Pct(p.CpuAverage)), ("peak", Fmt.Pct(p.CpuPeak)) });
        }

        foreach (var proc in p.TopProcesses.Where(x => x.CpuPercent >= 20))
        {
            var known = ProcessKnowledge.Find(proc.Name);
            yield return F.Make("perf.process.cpu", proc.Name.ToLowerInvariant(), Module, proc.CpuPercent >= 50 ? Severity.Medium : Severity.Low, Confidence.Medium, src,
                new($"התהליך {proc.Name} צורך {Fmt.Pct(proc.CpuPercent)} מהמעבד", $"{proc.Name} uses {Fmt.Pct(proc.CpuPercent)} CPU"),
                ProcessKnowledge.Explain(proc.Name, proc.Company, proc.Description),
                known?.Advice ?? new("אם התהליך אינו מוכר לך – בדוק את הנתיב והחתימה הדיגיטלית. אם הוא שייך לתוכנה שאינה בשימוש שקול להסיר אותה.", "If you do not recognise the process, check its path and signature. If it belongs to unused software consider removing it."),
                F.NoChangeRisk, new("הפחתת עומס.", "Reduced load."),
                evidence: new[] { ("cpu", Fmt.Pct(proc.CpuPercent)), ("path", proc.Path ?? "-"), ("signature", proc.Signature.ToString()) });
        }

        if (p.TotalMemoryBytes > 0)
        {
            if (p.MemoryUsedPercent >= 80)
                yield return F.Make("perf.memory.high", "", Module, p.MemoryUsedPercent >= 92 ? Severity.High : Severity.Medium, Confidence.Medium, "WMI Win32_OperatingSystem / Memory counters",
                    new("שימוש גבוה בזיכרון RAM", "High RAM usage"),
                    new($"בשימוש {Fmt.Pct(p.MemoryUsedPercent)} מתוך {Fmt.Bytes(p.TotalMemoryBytes)}. כאשר הזיכרון מתמלא Windows עובר לקובץ ההחלפה בדיסק והמחשב מאט.", $"{Fmt.Pct(p.MemoryUsedPercent)} of {Fmt.Bytes(p.TotalMemoryBytes)} in use. When memory fills up Windows pages to disk and the PC slows down."),
                    new("סגור תוכנות ולשוניות שאינן בשימוש והשבת תוכנות הפעלה מיותרות. אם המצב חוזר – שקול שדרוג RAM.", "Close unused programs and tabs and disable unneeded startup apps. If it recurs consider a RAM upgrade."),
                    F.NoChangeRisk, new("תגובה מהירה יותר.", "Better responsiveness."),
                    evidence: new[] { ("used", Fmt.Pct(p.MemoryUsedPercent)), ("total", Fmt.Bytes(p.TotalMemoryBytes)) });

            if (p.CommitLimitBytes is > 0 && p.CommittedBytes is { } committed && committed * 100.0 / p.CommitLimitBytes.Value >= 90)
                yield return F.Make("perf.commit.high", "", Module, Severity.High, Confidence.High, "Performance counter Memory\\% Committed Bytes In Use",
                    new("זיכרון מוקצה קרוב לגבול", "Committed memory near the limit"),
                    new("סך הזיכרון שהוקצה קרוב לגבול (RAM + קובץ החלפה). תוכנות עלולות לקרוס עם שגיאת 'זיכרון לא מספיק'.", "Total committed memory is near the limit (RAM + page file). Programs may crash with 'out of memory'."),
                    new("סגור תוכנות, ודא שקובץ ההחלפה מנוהל ע\"י המערכת ושיש מקום פנוי בכונן C.", "Close programs, ensure the page file is system-managed and drive C has free space."),
                    F.NoChangeRisk, new("מניעת קריסות.", "Prevents crashes."),
                    evidence: new[] { ("committed", Fmt.Bytes(committed)), ("limit", Fmt.Bytes(p.CommitLimitBytes.Value)) });

            var memProcs = p.TopProcesses.Where(x => x.WorkingSetBytes > p.TotalMemoryBytes * 0.15).ToList();
            foreach (var proc in memProcs)
                yield return F.Make("perf.process.memory", proc.Name.ToLowerInvariant(), Module, Severity.Low, Confidence.Medium, "Process working set",
                    new($"{proc.Name} משתמש ב-{Fmt.Bytes(proc.WorkingSetBytes)} זיכרון", $"{proc.Name} uses {Fmt.Bytes(proc.WorkingSetBytes)} of memory"),
                    ProcessKnowledge.Explain(proc.Name, proc.Company, proc.Description),
                    ProcessKnowledge.Find(proc.Name)?.Advice ?? new("שקול לסגור את התוכנה כשאינה בשימוש.", "Consider closing it when not in use."),
                    F.NoChangeRisk, new("שחרור זיכרון.", "Frees memory."), evidence: ("workingSet", Fmt.Bytes(proc.WorkingSetBytes)));

            foreach (var proc in p.TopProcesses.Where(x => x.PrivateBytesGrowth > 50L * 1024 * 1024 && x.PrivateBytes > 500UL * 1024 * 1024))
                yield return F.Make("perf.memory.leak", proc.Name.ToLowerInvariant(), Module, Severity.Low, Confidence.Low, "Process private bytes trend",
                    new($"חשד לדליפת זיכרון ב-{proc.Name}", $"Possible memory leak in {proc.Name}"),
                    new($"הזיכרון הפרטי של התהליך גדל ב-{Fmt.Bytes(proc.PrivateBytesGrowth)} בזמן דגימה קצר. זה עשוי להיות שימוש תקין (טעינת נתונים) – נדרשת מדידה ארוכה יותר לאישור.", $"Private memory grew by {Fmt.Bytes(proc.PrivateBytesGrowth)} during a short sample. This may be normal (loading data) – a longer measurement is needed to confirm."),
                    new("עקוב בסריקה חוזרת. אם הגידול נמשך – עדכן או הפעל מחדש את התוכנה.", "Watch in a follow-up scan. If growth continues – update or restart the program."),
                    F.NoChangeRisk, new("מניעת האטה הדרגתית.", "Prevents gradual slowdown."), evidence: new[] { ("growth", Fmt.Bytes(proc.PrivateBytesGrowth)), ("private", Fmt.Bytes(proc.PrivateBytes)) });
        }

        foreach (var d in p.Disks.Where(d => d.ActiveTimePercent >= 80 || d.AvgResponseMs >= 50))
            yield return F.Make("perf.disk.busy", d.Name, Module, d.ActiveTimePercent >= 95 || d.AvgResponseMs >= 100 ? Severity.High : Severity.Medium, Confidence.Medium, "Performance counter PhysicalDisk(*)",
                new($"עומס גבוה על הדיסק {d.Name}", $"High load on disk {d.Name}"),
                new($"הדיסק עסוק {Fmt.Pct(d.ActiveTimePercent)} מהזמן עם זמן תגובה ממוצע של {Fmt.Num(d.AvgResponseMs)}ms. ערכים מעל 50ms גורמים להאטה מורגשת.", $"The disk is busy {Fmt.Pct(d.ActiveTimePercent)} of the time with {Fmt.Num(d.AvgResponseMs)}ms average response. Above 50ms causes noticeable slowness."),
                new("בדוק אילו תהליכים כותבים לדיסק (עדכונים, אינדוקס, סנכרון). בכונן HDD – שדרוג ל-SSD ישפר משמעותית.", "Check which processes write to disk (updates, indexing, sync). On an HDD – upgrading to an SSD helps significantly."),
                F.NoChangeRisk, new("שיפור זמני תגובה.", "Better response times."), evidence: new[] { ("active", Fmt.Pct(d.ActiveTimePercent)), ("latencyMs", Fmt.Num(d.AvgResponseMs)), ("queue", Fmt.Num(d.QueueLength)) });

        if (p.GpuPercent is >= 90)
            yield return F.Make("perf.gpu.high", "", Module, Severity.Info, Confidence.Medium, "Performance counter GPU Engine(*)\\Utilization Percentage",
                new("עומס גבוה על כרטיס המסך", "High GPU load"),
                new($"ניצול GPU {Fmt.Pct(p.GpuPercent.Value)}. תקין בזמן משחק או וידאו; חריג במנוחה.", $"GPU utilization {Fmt.Pct(p.GpuPercent.Value)}. Normal while gaming or playing video; abnormal when idle."),
                new("אם המחשב במנוחה – בדוק אילו תהליכים משתמשים ב-GPU במנהל המשימות.", "If idle – check GPU usage per process in Task Manager."), F.NoChangeRisk, new("זיהוי עומס לא צפוי.", "Identifies unexpected load."));

        if (p.TotalMemoryBytes > 0 && p.TotalMemoryBytes < 7.5 * GB)
            yield return F.Make("perf.ram.low", "", Module, p.TotalMemoryBytes < 3.8 * GB ? Severity.High : Severity.Medium, Confidence.High, "WMI Win32_ComputerSystem.TotalPhysicalMemory",
                new("כמות זיכרון RAM נמוכה", "Low installed RAM"),
                new($"מותקנים {Fmt.Bytes(p.TotalMemoryBytes)}. Windows 11 עם דפדפן ותוכנות משרד דורש בפועל 8GB לפחות לעבודה נוחה.", $"{Fmt.Bytes(p.TotalMemoryBytes)} installed. Windows 11 with a browser and office apps practically needs at least 8GB."),
                new("המלצת שדרוג: הגדלת RAM ל-16GB (אם הלוח תומך – ראה פרטי חריצים בחומרה).", "Upgrade recommendation: increase RAM to 16GB (if supported – see slot details under Hardware)."),
                F.NoChangeRisk, new("שיפור משמעותי בריבוי משימות.", "Significant multitasking improvement."), evidence: ("ram", Fmt.Bytes(p.TotalMemoryBytes)));
    }
}
