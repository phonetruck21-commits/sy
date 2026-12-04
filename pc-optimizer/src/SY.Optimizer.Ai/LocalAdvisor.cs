using System.Text;
using SY.Optimizer.Core.Actions;
using SY.Optimizer.Core.Diagnostics;
using SY.Optimizer.Core.History;
using SY.Optimizer.Core.Models;

namespace SY.Optimizer.Ai;

/// <summary>
/// The built-in "AI technician": deterministic, offline, no API. It prioritises findings by their documented score impact,
/// surfaces correlated root causes (rules prefixed "ai."), separates quick safe wins from changes that need care,
/// and lists what could not be verified. Cloud models are optional extras on top of this.
/// </summary>
public static class LocalAdvisor
{
    public static string Advise(ScanRecord scan, Lang lang)
    {
        string T(string he, string en) => lang == Lang.He ? he : en;
        var sb = new StringBuilder();
        var f = scan.Findings;
        sb.AppendLine(T($"ציון בריאות: {scan.Metrics.Score}/100 ({HealthScore.GradeOf(scan.Metrics.Score).Get(lang)}). נמצאו {f.Count} ממצאים.",
                        $"Health score: {scan.Metrics.Score}/100 ({HealthScore.GradeOf(scan.Metrics.Score).Get(lang)}). {f.Count} findings."));
        if (f.Count == 0) { sb.AppendLine(T("לא נמצאו בעיות במדדים שנבדקו.", "No issues were found in the checked metrics.")); return sb.ToString(); }

        var rootCauses = f.Where(x => x.RuleId.StartsWith("ai.", StringComparison.Ordinal)).ToList();
        if (rootCauses.Count > 0)
        {
            sb.AppendLine().AppendLine(T("■ גורמי שורש אפשריים (מתאם בין כמה מדדים):", "■ Likely root causes (correlated signals):"));
            foreach (var r in rootCauses) sb.AppendLine($"  • {r.Title.Get(lang)} – {r.Explanation.Get(lang)} [{Labels.Of(r.Confidence).Get(lang)}]");
        }

        var top = f.Where(x => x.Severity >= Severity.Medium).OrderByDescending(HealthScore.Deduction).Take(5).ToList();
        if (top.Count > 0)
        {
            sb.AppendLine().AppendLine(T("■ סדר עדיפויות מומלץ:", "■ Recommended priority order:"));
            int i = 1;
            foreach (var x in top) sb.AppendLine($"  {i++}. {x.Title.Get(lang)} → {x.Recommendation.Get(lang)}");
        }

        var quick = f.Where(x => x.Fix is not null && ActionCatalog.Get(x.Fix.ActionId) is { } d && d.Reversibility is Reversibility.Reversible or Reversibility.NotApplicable && !d.Significant).ToList();
        if (quick.Count > 0)
        {
            sb.AppendLine().AppendLine(T($"■ {quick.Count} תיקונים מהירים ובטוחים (ניתנים לביטול או ללא שינוי מהותי):", $"■ {quick.Count} quick, safe fixes (reversible or non-invasive):"));
            foreach (var x in quick.Take(8)) sb.AppendLine($"  • {x.Title.Get(lang)}");
        }

        var careful = f.Where(x => x.Fix is not null && ActionCatalog.Get(x.Fix.ActionId) is { } d && (d.Significant || d.Reversibility == Reversibility.Irreversible)).ToList();
        if (careful.Count > 0)
        {
            sb.AppendLine().AppendLine(T("■ פעולות שדורשות שיקול דעת (לא הפיכות או מהותיות – תיווצר נקודת שחזור):", "■ Changes that need care (irreversible or significant – a restore point is created):"));
            foreach (var x in careful.Take(8)) sb.AppendLine($"  • {x.Title.Get(lang)}");
        }

        var upgrades = f.Where(x => x.RuleId.StartsWith("upgrade.", StringComparison.Ordinal)).ToList();
        if (upgrades.Count > 0)
        {
            sb.AppendLine().AppendLine(T("■ המלצות שדרוג חומרה:", "■ Hardware upgrade recommendations:"));
            foreach (var x in upgrades) sb.AppendLine($"  • {x.Title.Get(lang)} – {x.Recommendation.Get(lang)}");
        }

        if (scan.Gaps.Count > 0)
        {
            sb.AppendLine().AppendLine(T($"■ {scan.Gaps.Count} נתונים לא ניתנו לאימות בסריקה זו, למשל:", $"■ {scan.Gaps.Count} items could not be verified in this scan, e.g.:"));
            foreach (var g in scan.Gaps.Take(5)) sb.AppendLine($"  • {g.Reason.Get(lang)}");
        }
        sb.AppendLine().AppendLine(T("הניתוח מבוסס על כללים מקומיים בלבד, ללא שליחת מידע מהמחשב.", "This analysis uses local rules only; no data left the computer."));
        return sb.ToString();
    }
}
