using System.Text;
using SY.Optimizer.Core.Branding;
using SY.Optimizer.Core.Diagnostics;
using SY.Optimizer.Core.Models;
using SY.Optimizer.Data;

namespace SY.Optimizer.Reports;

public static class DataExport
{
    public static string ToJson(ReportModel m) => Json.Serialize(new
    {
        product = Brand.ProductName,
        version = Brand.Version,
        owner = Brand.Owner,
        generatedAt = m.GeneratedAt,
        language = m.Lang.ToString(),
        technician = m.TechnicianName,
        customer = m.CustomerName ?? m.Scan.CustomerName,
        ticket = m.TicketNumber,
        scan = new { m.Scan.Id, m.Scan.Timestamp, mode = m.Scan.Mode.ToString(), computer = m.Scan.ComputerLabel, m.Scan.Metrics },
        findings = m.Scan.Findings,
        unverified = m.Scan.Gaps,
        actions = m.Actions,
        bytesFreed = m.BytesFreed,
        comparison = m.Comparison is null ? null : new
        {
            beforeScanId = m.Comparison.Before.Id, afterScanId = m.Comparison.After.Id, scoreDelta = m.Comparison.ScoreDelta,
            resolved = m.Comparison.Resolved.Select(f => f.Id), @new = m.Comparison.New.Select(f => f.Id), metrics = m.Comparison.Metrics,
        },
    }, indented: true);

    /// <summary>CSV of findings (UTF-8 with BOM so Excel opens Hebrew correctly).</summary>
    public static byte[] FindingsCsv(ReportModel m)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", new[] { "id", m.T("מודול", "module"), m.T("חומרה", "severity"), m.T("ודאות", "confidence"), m.T("כותרת", "title"), m.T("הסבר", "explanation"), m.T("המלצה", "recommendation"), m.T("סיכון", "risk"), m.T("השפעה", "impact"), m.T("מקור", "source"), m.T("תיקון זמין", "fix available") }.Select(Csv)));
        foreach (var f in m.Scan.Findings)
            sb.AppendLine(string.Join(",", new[] { f.Id, m.T(Labels.Of(f.Module)), m.T(Labels.Of(f.Severity)), m.T(Labels.Of(f.Confidence)), m.T(f.Title), m.T(f.Explanation), m.T(f.Recommendation), m.T(f.Risk), m.T(f.Impact), f.Source, f.Fix?.ActionId ?? "" }.Select(Csv)));
        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }

    public static byte[] ActionsCsv(ReportModel m)
    {
        var sb = new StringBuilder();
        sb.AppendLine("id,timestamp,action,title,command,status,error,reversibility,undone,bytes_freed");
        foreach (var a in m.Actions)
            sb.AppendLine(string.Join(",", new[] { a.Id.ToString(), a.Timestamp.ToString("O"), a.ActionId, a.Title, a.Command, a.Status.ToString(), a.Error ?? "", a.Reversibility.ToString(), a.Undone.ToString(), a.BytesFreed.ToString() }.Select(Csv)));
        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }

    static string Csv(string s)
    {
        s ??= "";
        // Neutralise spreadsheet formula injection.
        if (s.Length > 0 && "=+-@\t\r".Contains(s[0])) s = "'" + s;
        return "\"" + s.Replace("\"", "\"\"") + "\"";
    }
}
