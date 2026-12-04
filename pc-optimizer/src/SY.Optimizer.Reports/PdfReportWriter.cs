using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SY.Optimizer.Core.Branding;
using SY.Optimizer.Core.Diagnostics;
using SY.Optimizer.Core.Execution;
using SY.Optimizer.Core.Models;

namespace SY.Optimizer.Reports;

/// <summary>PDF technician report with full Hebrew RTL support (QuestPDF, text shaping via HarfBuzz).</summary>
public static class PdfReportWriter
{
    static readonly string[] Fonts = { "DejaVu Sans" };
    const string Dark = "#070b16", Yellow = "#ffd21f", Blue = "#1e6bff";

    static PdfReportWriter()
    {
        QuestPDF.Settings.License = LicenseType.Community;
        // Embedded font (full Hebrew coverage) so PDFs render identically on every machine; system fonts are not relied upon.
        var asm = typeof(PdfReportWriter).Assembly;
        foreach (var name in new[] { "DejaVuSans.ttf", "DejaVuSans-Bold.ttf" })
        {
            using var s = asm.GetManifestResourceStream("SY.Optimizer.Reports.Fonts." + name)
                ?? throw new InvalidOperationException("Embedded font missing: " + name);
            QuestPDF.Drawing.FontManager.RegisterFontFromStream(s);
        }
    }

    public static byte[] Render(ReportModel m)
    {
        var rtl = m.Lang == Lang.He;
        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(28);
                page.DefaultTextStyle(t => t.FontFamily(Fonts).FontSize(10).FontColor("#1a1f2e"));
                if (rtl) page.ContentFromRightToLeft(); else page.ContentFromLeftToRight();

                page.Header().Background(Dark).Padding(12).Row(row =>
                {
                    if (m.LogoPng is { Length: > 0 }) row.ConstantItem(54).Height(54).Image(m.LogoPng).FitArea();
                    row.RelativeItem().PaddingHorizontal(10).Column(col =>
                    {
                        col.Item().Text(Brand.ProductName).FontSize(18).Bold().FontColor(Yellow);
                        col.Item().Text(ReportModel.BrandLine(m.Lang)).FontSize(8).FontColor(Colors.White);
                        col.Item().Text(m.T("דוח שירות טכנאי", "Technician service report")).FontSize(11).FontColor(Colors.White);
                    });
                    row.ConstantItem(80).AlignMiddle().Column(col =>
                    {
                        col.Item().AlignCenter().Text(m.Scan.Metrics.Score.ToString()).FontSize(26).Bold().FontColor(ScoreColor(m.Scan.Metrics.Score));
                        col.Item().AlignCenter().Text(m.T(m.Grade)).FontSize(8).FontColor(Colors.White);
                    });
                });

                page.Content().PaddingVertical(8).Column(col =>
                {
                    col.Spacing(6);
                    Heading(col, m.T("פרטי הבדיקה", "Inspection details"));
                    KeyValues(col, new[]
                    {
                        (m.T("תאריך הבדיקה", "Scan date"), Fmt.DateTimeShort(m.Scan.Timestamp)),
                        (m.T("מצב סריקה", "Scan mode"), m.T(Labels.Of(m.Scan.Mode))),
                        (m.T("שם הלקוח", "Customer"), m.CustomerName ?? m.Scan.CustomerName ?? m.T("לא נמסר", "Not provided")),
                        (m.T("טלפון לקוח", "Customer phone"), m.CustomerPhone ?? "—"),
                        (m.T("מספר קריאה", "Ticket"), m.TicketNumber ?? "—"),
                        (m.T("טכנאי", "Technician"), m.TechnicianName ?? "—"),
                        (m.T("מזהה מחשב", "Computer"), m.Scan.ComputerLabel),
                    });

                    Heading(col, m.T("פרטי המחשב", "Computer details"));
                    KeyValues(col, m.Scan.Metrics.Machine.Select(l => (m.T(l.Label), l.Value == Labels.NotAvailable.He ? m.T(Labels.NotAvailable) : l.Value)));

                    col.Item().PaddingTop(6).Row(r =>
                    {
                        Tile(r, m.T("ממצאים", "Findings"), m.Scan.Findings.Count.ToString());
                        Tile(r, m.T("קריטי / גבוה", "Critical / High"), $"{m.Findings.Count(f => f.Severity == Severity.Critical)} / {m.Findings.Count(f => f.Severity == Severity.High)}");
                        Tile(r, m.T("פעולות שבוצעו", "Actions done"), m.Actions.Count(a => a.Status == ActionStatus.Succeeded).ToString());
                        Tile(r, m.T("נפח שהתפנה", "Space freed"), Fmt.Bytes(m.BytesFreed));
                    });

                    if (m.Comparison is { } c)
                    {
                        Heading(col, m.T("לפני ואחרי", "Before and after"));
                        col.Item().Table(t =>
                        {
                            t.ColumnsDefinition(cd => { cd.RelativeColumn(3); cd.RelativeColumn(2); cd.RelativeColumn(2); });
                            HeaderCell(t, m.T("מדד", "Metric")); HeaderCell(t, m.T("לפני", "Before")); HeaderCell(t, m.T("אחרי", "After"));
                            foreach (var mc in c.Metrics)
                            {
                                var bg = mc.Improved ? "#eafaf1" : mc.Worsened ? "#fdecea" : "#ffffff";
                                t.Cell().Background(bg).Padding(3).Text(m.T(mc.Name));
                                t.Cell().Background(bg).Padding(3).Text(mc.Before);
                                t.Cell().Background(bg).Padding(3).Text(mc.After);
                            }
                        });
                    }

                    Heading(col, m.T("תקלות וממצאים שהתגלו", "Issues found"));
                    if (!m.Findings.Any()) col.Item().Text(m.T("לא נמצאו ממצאים.", "No findings."));
                    foreach (var f in m.Findings)
                    {
                        col.Item().ShowEntire().Border(1).BorderColor("#e1e4ea").Padding(6).Column(fc =>
                        {
                            fc.Item().Row(r =>
                            {
                                r.AutoItem().Background(SevColor(f.Severity)).PaddingHorizontal(5).Text(m.T(Labels.Of(f.Severity))).FontColor(Colors.White).FontSize(8);
                                r.AutoItem().PaddingHorizontal(5).Text(m.T(Labels.Of(f.Module))).FontSize(8).FontColor(Colors.Grey.Darken1);
                                r.RelativeItem().Text(m.T(f.Title)).Bold();
                            });
                            fc.Item().Text(m.T(f.Explanation));
                            fc.Item().Text(t => { t.Span(m.T("המלצה: ", "Recommendation: ")).SemiBold(); t.Span(m.T(f.Recommendation)); });
                            fc.Item().Text(t => { t.Span(m.T("סיכון: ", "Risk: ")).SemiBold(); t.Span(m.T(f.Risk)); t.Span("  ·  "); t.Span(m.T("השפעה: ", "Impact: ")).SemiBold(); t.Span(m.T(f.Impact)); });
                            fc.Item().Text($"{m.T(Labels.Of(f.Confidence))} · {m.T("מקור", "Source")}: {f.Source}").FontSize(7).FontColor(Colors.Grey.Darken1);
                        });
                    }

                    Heading(col, m.T("פעולות שבוצעו", "Actions performed"));
                    if (m.Actions.Count == 0) col.Item().Text(m.T("לא בוצעו שינויים במחשב.", "No changes were made to the computer."));
                    else col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(cd => { cd.ConstantColumn(70); cd.RelativeColumn(3); cd.RelativeColumn(4); cd.RelativeColumn(2); });
                        HeaderCell(t, m.T("זמן", "Time")); HeaderCell(t, m.T("פעולה", "Action")); HeaderCell(t, m.T("פקודה", "Command")); HeaderCell(t, m.T("תוצאה", "Result"));
                        foreach (var a in m.Actions)
                        {
                            t.Cell().Padding(3).Text(Fmt.DateTimeShort(a.Timestamp)).FontSize(8);
                            t.Cell().Padding(3).Text(a.Title);
                            t.Cell().Padding(3).Text(a.Command).FontSize(7);
                            t.Cell().Padding(3).Text(a.Status == ActionStatus.Succeeded ? (a.Undone ? m.T("בוצע ובוטל", "Undone") : m.T("הצליח", "OK")) : a.Status == ActionStatus.Failed ? m.T("נכשל", "Failed") : a.Status.ToString())
                                .FontColor(a.Status == ActionStatus.Failed ? "#b00020" : "#1e8449");
                        }
                    });

                    Heading(col, m.T("המלצות לשדרוג חומרה", "Hardware upgrade recommendations"));
                    var ups = m.UpgradeRecommendations.ToList();
                    if (ups.Count == 0) col.Item().Text(m.T("אין המלצות שדרוג על סמך הנתונים שנאספו.", "No upgrade recommendations based on the collected data."));
                    foreach (var u in ups) col.Item().Text(t => { t.Span("• " + m.T(u.Title).TrimEnd(':') + " – ").SemiBold(); t.Span(m.T(u.Recommendation)); });

                    Heading(col, m.T("המלצות להמשך טיפול", "Follow-up recommendations"));
                    var follow = m.FollowUp.ToList();
                    if (follow.Count == 0) col.Item().Text(m.T("אין המלצות פתוחות.", "No open recommendations."));
                    var i = 1;
                    foreach (var f in follow) col.Item().Text(t => { t.Span($"{i++}. " + m.T(f.Title).TrimEnd(':') + " – ").SemiBold(); t.Span(m.T(f.Recommendation)); });

                    Heading(col, m.T("ממצאים שלא ניתן היה לאמת", "Items that could not be verified"));
                    if (m.Scan.Gaps.Count == 0) col.Item().Text(m.T("כל הנתונים נאספו.", "All data was collected."));
                    foreach (var g in m.Scan.Gaps) col.Item().Text($"• {m.T(Labels.Of(g.Module))}: {m.T(g.Reason)}");

                    if (!string.IsNullOrWhiteSpace(m.Notes)) { Heading(col, m.T("הערות הטכנאי", "Technician notes")); col.Item().Text(m.Notes); }
                });

                page.Footer().BorderTop(2).BorderColor(Dark).PaddingTop(4).Row(r =>
                {
                    r.RelativeItem().Text($"{Brand.ProductName} v{Brand.Version} · {ReportModel.BrandLine(m.Lang)}").FontSize(7).FontColor(Colors.Grey.Darken1);
                    r.AutoItem().Text(t => { t.CurrentPageNumber().FontSize(7); t.Span(" / ").FontSize(7); t.TotalPages().FontSize(7); });
                });
            });
        });
        return doc.GeneratePdf();
    }

    static void Heading(ColumnDescriptor col, string text) =>
        col.Item().PaddingTop(8).BorderBottom(2).BorderColor(Yellow).PaddingBottom(2).Text(text).FontSize(13).Bold().FontColor(Blue);

    static void KeyValues(ColumnDescriptor col, IEnumerable<(string Key, string Value)> rows) =>
        col.Item().Table(t =>
        {
            t.ColumnsDefinition(cd => { cd.ConstantColumn(140); cd.RelativeColumn(); });
            foreach (var (k, v) in rows)
            {
                t.Cell().BorderBottom(0.5f).BorderColor("#eeeeee").Padding(2).Text(k).SemiBold().FontColor("#555555");
                t.Cell().BorderBottom(0.5f).BorderColor("#eeeeee").Padding(2).Text(v);
            }
        });

    static void HeaderCell(TableDescriptor t, string text) => t.Cell().Background(Dark).Padding(3).Text(text).FontColor(Colors.White).SemiBold();

    static void Tile(RowDescriptor r, string label, string value) =>
        r.RelativeItem().Padding(3).Background("#f4f7ff").BorderTop(3).BorderColor(Blue).Padding(6).Column(c =>
        {
            c.Item().ContentFromLeftToRight().AlignCenter().Text(value).FontSize(14).Bold(); // numbers + units read LTR inside RTL pages
            c.Item().AlignCenter().Text(label).FontSize(8).FontColor("#555555");
        });

    static string SevColor(Severity s) => s switch { Severity.Critical => "#b00020", Severity.High => "#ff4d4f", Severity.Medium => "#f5a623", Severity.Low => Blue, _ => "#888888" };
    static string ScoreColor(int s) => s >= 75 ? "#2ecc71" : s >= 50 ? Yellow : "#ff4d4f";
}
