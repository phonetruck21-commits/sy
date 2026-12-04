using System.Net;
using System.Text;
using SY.Optimizer.Core.Branding;
using SY.Optimizer.Core.Diagnostics;
using SY.Optimizer.Core.Execution;
using SY.Optimizer.Core.Models;

namespace SY.Optimizer.Reports;

/// <summary>Self-contained, printable HTML report (RTL in Hebrew). No external resources are loaded.</summary>
public static class HtmlReportWriter
{
    static string E(string? s) => WebUtility.HtmlEncode(s ?? "");

    public static string Render(ReportModel m)
    {
        var he = m.Lang == Lang.He;
        var sb = new StringBuilder();
        sb.Append($"<!DOCTYPE html><html lang=\"{(he ? "he" : "en")}\" dir=\"{(he ? "rtl" : "ltr")}\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">");
        sb.Append($"<title>{E(Brand.ProductName)} – {E(m.T("דוח טכנאי", "Technician report"))}</title><style>{Css}</style></head><body>");

        sb.Append("<header class=\"brand\">");
        if (m.LogoPng is { Length: > 0 }) sb.Append($"<img class=\"logo\" alt=\"S.Y\" src=\"data:image/png;base64,{Convert.ToBase64String(m.LogoPng)}\">");
        sb.Append($"<div><h1>{E(Brand.ProductName)}</h1><div class=\"sub\">{E(ReportModel.BrandLine(m.Lang))}</div></div>");
        sb.Append($"<div class=\"score s{Band(m.Scan.Metrics.Score)}\"><b>{m.Scan.Metrics.Score}</b><span>{E(m.T(m.Grade))}</span></div></header>");

        sb.Append($"<h2>{E(m.T("פרטי הבדיקה", "Inspection details"))}</h2><table class=\"kv\">");
        Row(sb, m.T("תאריך הבדיקה", "Scan date"), Fmt.DateTimeShort(m.Scan.Timestamp));
        Row(sb, m.T("מצב סריקה", "Scan mode"), m.T(Labels.Of(m.Scan.Mode)));
        Row(sb, m.T("שם הלקוח", "Customer"), m.CustomerName ?? m.Scan.CustomerName ?? m.T("לא נמסר", "Not provided"));
        if (!string.IsNullOrWhiteSpace(m.CustomerPhone)) Row(sb, m.T("טלפון לקוח", "Customer phone"), m.CustomerPhone);
        if (!string.IsNullOrWhiteSpace(m.TicketNumber)) Row(sb, m.T("מספר קריאה", "Ticket"), m.TicketNumber);
        Row(sb, m.T("טכנאי", "Technician"), m.TechnicianName ?? "—");
        Row(sb, m.T("מזהה מחשב", "Computer"), m.Scan.ComputerLabel);
        Row(sb, m.T("הדוח הופק", "Generated"), Fmt.DateTimeShort(m.GeneratedAt));
        sb.Append("</table>");

        sb.Append($"<h2>{E(m.T("פרטי המחשב", "Computer details"))}</h2><table class=\"kv\">");
        foreach (var l in m.Scan.Metrics.Machine) Row(sb, m.T(l.Label), l.Value == Labels.NotAvailable.He ? m.T(Labels.NotAvailable) : l.Value);
        sb.Append("</table>");

        // Summary tiles
        var crit = m.Findings.Count(f => f.Severity == Severity.Critical); var high = m.Findings.Count(f => f.Severity == Severity.High);
        sb.Append("<div class=\"tiles\">");
        Tile(sb, m.T("ממצאים", "Findings"), m.Scan.Findings.Count.ToString());
        Tile(sb, m.T("קריטי / גבוה", "Critical / High"), $"{crit} / {high}");
        Tile(sb, m.T("פעולות שבוצעו", "Actions performed"), m.Actions.Count(a => a.Status == ActionStatus.Succeeded).ToString());
        Tile(sb, m.T("נפח שהתפנה", "Space freed"), Fmt.Bytes(m.BytesFreed));
        sb.Append("</div>");

        if (m.Comparison is { } c)
        {
            sb.Append($"<h2>{E(m.T("לפני ואחרי", "Before and after"))}</h2><table class=\"grid\"><tr><th>{E(m.T("מדד", "Metric"))}</th><th>{E(m.T("לפני", "Before"))}</th><th>{E(m.T("אחרי", "After"))}</th></tr>");
            foreach (var mc in c.Metrics)
                sb.Append($"<tr class=\"{(mc.Improved ? "up" : mc.Worsened ? "down" : "")}\"><td>{E(m.T(mc.Name))}</td><td>{E(mc.Before)}</td><td>{E(mc.After)}</td></tr>");
            sb.Append("</table>");
            sb.Append($"<p>{E(m.T($"נפתרו {c.Resolved.Count} ממצאים, {c.New.Count} חדשים, {c.Persisting.Count} נותרו.", $"{c.Resolved.Count} findings resolved, {c.New.Count} new, {c.Persisting.Count} remaining."))}</p>");
        }

        sb.Append($"<h2>{E(m.T("תקלות וממצאים שהתגלו", "Issues found"))}</h2>");
        if (!m.Findings.Any()) sb.Append($"<p>{E(m.T("לא נמצאו ממצאים.", "No findings."))}</p>");
        foreach (var f in m.Findings)
        {
            sb.Append($"<section class=\"finding sev{(int)f.Severity}\"><div class=\"fh\"><span class=\"badge\">{E(m.T(Labels.Of(f.Severity)))}</span><span class=\"mod\">{E(m.T(Labels.Of(f.Module)))}</span><h3>{E(m.T(f.Title))}</h3></div>");
            sb.Append($"<p>{E(m.T(f.Explanation))}</p><dl>");
            Dl(sb, m.T("המלצה", "Recommendation"), m.T(f.Recommendation));
            Dl(sb, m.T("סיכון אפשרי", "Possible risk"), m.T(f.Risk));
            Dl(sb, m.T("השפעה צפויה", "Expected impact"), m.T(f.Impact));
            Dl(sb, m.T("ודאות", "Confidence"), m.T(Labels.Of(f.Confidence)));
            Dl(sb, m.T("מקור הנתונים", "Data source"), f.Source);
            sb.Append("</dl></section>");
        }

        sb.Append($"<h2>{E(m.T("פעולות שבוצעו", "Actions performed"))}</h2>");
        if (m.Actions.Count == 0) sb.Append($"<p>{E(m.T("לא בוצעו שינויים במחשב.", "No changes were made to the computer."))}</p>");
        else
        {
            sb.Append($"<table class=\"grid\"><tr><th>{E(m.T("זמן", "Time"))}</th><th>{E(m.T("פעולה", "Action"))}</th><th>{E(m.T("פקודה", "Command"))}</th><th>{E(m.T("תוצאה", "Result"))}</th><th>{E(m.T("הפיכות", "Reversibility"))}</th></tr>");
            foreach (var a in m.Actions)
                sb.Append($"<tr><td>{E(Fmt.DateTimeShort(a.Timestamp))}</td><td>{E(a.Title)}</td><td><code>{E(a.Command)}</code></td><td class=\"st{a.Status}\">{E(StatusText(m, a))}</td><td>{E(m.T(Labels.Of(a.Reversibility)))}</td></tr>");
            sb.Append("</table>");
        }

        var upgrades = m.UpgradeRecommendations.ToList();
        sb.Append($"<h2>{E(m.T("המלצות לשדרוג חומרה", "Hardware upgrade recommendations"))}</h2>");
        if (upgrades.Count == 0) sb.Append($"<p>{E(m.T("אין המלצות שדרוג על סמך הנתונים שנאספו.", "No upgrade recommendations based on the collected data."))}</p>");
        else { sb.Append("<ul>"); foreach (var u in upgrades) sb.Append($"<li><b>{E(m.T(u.Title))}</b> – {E(m.T(u.Recommendation))}</li>"); sb.Append("</ul>"); }

        var follow = m.FollowUp.ToList();
        sb.Append($"<h2>{E(m.T("המלצות להמשך טיפול", "Follow-up recommendations"))}</h2>");
        if (follow.Count == 0) sb.Append($"<p>{E(m.T("אין המלצות פתוחות.", "No open recommendations."))}</p>");
        else { sb.Append("<ol>"); foreach (var f in follow) sb.Append($"<li><b>{E(m.T(f.Title))}</b> – {E(m.T(f.Recommendation))}</li>"); sb.Append("</ol>"); }

        sb.Append($"<h2>{E(m.T("ממצאים שלא ניתן היה לאמת", "Items that could not be verified"))}</h2>");
        if (m.Scan.Gaps.Count == 0) sb.Append($"<p>{E(m.T("כל הנתונים נאספו.", "All data was collected."))}</p>");
        else { sb.Append("<ul>"); foreach (var g in m.Scan.Gaps) sb.Append($"<li>{E(m.T(Labels.Of(g.Module)))}: {E(m.T(g.Reason))}</li>"); sb.Append("</ul>"); }

        if (!string.IsNullOrWhiteSpace(m.Notes)) sb.Append($"<h2>{E(m.T("הערות הטכנאי", "Technician notes"))}</h2><p>{E(m.Notes)}</p>");

        sb.Append($"<footer>{E(Brand.ProductName)} v{E(Brand.Version)} · {E(ReportModel.BrandLine(m.Lang))}<br>{E(m.T("הדוח מבוסס על נתונים שנאספו מהמחשב בזמן הבדיקה. ציון הבריאות מחושב לפי נוסחה מתועדת ואינו מהווה אחריות.", "This report is based on data collected from the computer at inspection time. The health score uses a documented formula and is not a warranty."))}</footer>");
        sb.Append("</body></html>");
        return sb.ToString();
    }

    static string StatusText(ReportModel m, JournalEntry a) => a.Status switch
    {
        ActionStatus.Succeeded => a.Undone ? m.T("בוצע ובוטל", "Done, then undone") : m.T("הצליח", "Succeeded"),
        ActionStatus.Failed => m.T("נכשל", "Failed") + (a.Error is null ? "" : $": {a.Error}"),
        ActionStatus.Cancelled => m.T("בוטל", "Cancelled"),
        _ => m.T("דולג", "Skipped"),
    };

    static int Band(int score) => score >= 75 ? 3 : score >= 50 ? 2 : 1;
    static void Row(StringBuilder sb, string k, string v) => sb.Append($"<tr><th>{E(k)}</th><td>{E(v)}</td></tr>");
    static void Dl(StringBuilder sb, string k, string v) => sb.Append($"<dt>{E(k)}</dt><dd>{E(v)}</dd>");
    static void Tile(StringBuilder sb, string k, string v) => sb.Append($"<div class=\"tile\"><b>{E(v)}</b><span>{E(k)}</span></div>");

    const string Css = """
        :root{--dark:#070b16;--yellow:#ffd21f;--blue:#1e6bff}
        *{box-sizing:border-box}body{font-family:"Segoe UI",Arial,"Noto Sans Hebrew",sans-serif;color:#1a1f2e;margin:0;padding:24px;max-width:1000px;margin-inline:auto;line-height:1.5}
        .brand{display:flex;align-items:center;gap:16px;background:var(--dark);color:#fff;padding:18px 22px;border-radius:14px;border-bottom:4px solid var(--yellow)}
        .brand h1{margin:0;font-size:24px;color:var(--yellow)}.brand .sub{opacity:.85;font-size:13px}.logo{width:64px;height:64px;border-radius:10px}
        .score{margin-inline-start:auto;text-align:center;border-radius:50%;width:96px;height:96px;display:flex;flex-direction:column;justify-content:center;border:5px solid}
        .score b{font-size:32px}.score span{font-size:11px}.s3{border-color:#2ecc71}.s2{border-color:var(--yellow)}.s1{border-color:#ff4d4f}
        h2{color:var(--blue);border-bottom:2px solid var(--yellow);padding-bottom:4px;margin-top:28px}
        table{border-collapse:collapse;width:100%}.kv th{text-align:start;width:220px;color:#555;font-weight:600}.kv td,.kv th{padding:5px 8px;border-bottom:1px solid #eee}
        .grid th{background:var(--dark);color:#fff;padding:6px 8px;text-align:start}.grid td{padding:6px 8px;border-bottom:1px solid #e5e5e5;vertical-align:top}
        .grid tr.up td{background:#eafaf1}.grid tr.down td{background:#fdecea}
        .tiles{display:flex;gap:12px;margin:18px 0;flex-wrap:wrap}.tile{flex:1;min-width:150px;background:#f4f7ff;border-radius:10px;padding:12px;text-align:center;border-top:4px solid var(--blue)}
        .tile b{display:block;font-size:22px}.tile span{font-size:12px;color:#555}
        .finding{border:1px solid #e1e4ea;border-inline-start:6px solid #999;border-radius:10px;padding:10px 14px;margin:10px 0;page-break-inside:avoid}
        .finding h3{display:inline;font-size:16px;margin:0 8px}.badge{background:#999;color:#fff;border-radius:6px;padding:1px 8px;font-size:12px}.mod{font-size:12px;color:#666}
        .sev4{border-inline-start-color:#b00020}.sev4 .badge{background:#b00020}.sev3{border-inline-start-color:#ff4d4f}.sev3 .badge{background:#ff4d4f}
        .sev2{border-inline-start-color:#f5a623}.sev2 .badge{background:#f5a623}.sev1{border-inline-start-color:var(--blue)}.sev1 .badge{background:var(--blue)}
        dl{display:grid;grid-template-columns:140px 1fr;gap:2px 10px;font-size:14px;margin:6px 0}dt{color:#666;font-weight:600}dd{margin:0}
        code{font-family:Consolas,monospace;font-size:12px;direction:ltr;unicode-bidi:embed}.stFailed{color:#b00020;font-weight:600}.stSucceeded{color:#1e8449}
        footer{margin-top:36px;padding-top:12px;border-top:2px solid var(--dark);font-size:12px;color:#666;text-align:center}
        @media print{body{padding:0}.brand{-webkit-print-color-adjust:exact;print-color-adjust:exact}}
        """;
}
