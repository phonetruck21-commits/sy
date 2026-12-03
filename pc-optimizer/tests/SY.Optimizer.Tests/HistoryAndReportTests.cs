using SY.Optimizer.Ai;
using SY.Optimizer.Core.Execution;
using SY.Optimizer.Core.History;
using SY.Optimizer.Core.Models;
using SY.Optimizer.Data;
using SY.Optimizer.Reports;
using static SY.Optimizer.Tests.TestData;

namespace SY.Optimizer.Tests;

public sealed class HistoryAndReportTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("syopt-db-").FullName;
    public void Dispose() { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); try { Directory.Delete(_dir, true); } catch { } }

    [Fact]
    public async Task History_RoundTripsScansJournalAndNotifications()
    {
        var store = new HistoryStore(new Database(Path.Combine(_dir, "h.db")));
        var rec = Record(70, Finding("storage.lowFree|C:", Severity.High));
        var id = store.SaveScan(rec);
        var back = store.GetScan(id)!;
        Assert.Equal(70, back.Metrics.Score);
        Assert.Equal("storage.lowFree|C:", Assert.Single(back.Findings).Id);
        Assert.Equal("Title storage.lowFree|C:", back.Findings[0].Title.En);

        var jid = await store.AddAsync(new JournalEntry { ActionId = "startup.disable", Title = "השבתה", Command = "x", Status = ActionStatus.Succeeded, Reversibility = Reversibility.Reversible, UndoState = "{}", Timestamp = DateTimeOffset.Now });
        await store.MarkUndoneAsync(jid, DateTimeOffset.Now);
        Assert.True(Assert.Single(await store.ListAsync()).Undone);

        store.AddNotification(Severity.Medium, new Bi("שלום", "Hello"));
        Assert.False(Assert.Single(store.ListNotifications()).Read);
        store.MarkAllNotificationsRead();
        Assert.True(store.ListNotifications()[0].Read);
    }

    [Fact]
    public void Comparison_ClassifiesResolvedNewPersisting()
    {
        var before = Record(60, Finding("a", Severity.High), Finding("b", Severity.Medium));
        var after = Record(80, Finding("b", Severity.Medium), Finding("c", Severity.Low));
        var c = ScanComparison.Compare(before, after);
        Assert.Equal("a", Assert.Single(c.Resolved).Id);
        Assert.Equal("c", Assert.Single(c.New).Id);
        Assert.Equal("b", Assert.Single(c.Persisting).Id);
        Assert.Equal(20, c.ScoreDelta);
    }

    [Fact]
    public void Degradation_AlertsOnScoreDrop()
    {
        var alerts = DegradationDetector.Detect(Record(85), Record(60));
        Assert.Contains(alerts, a => a.Message.En.Contains("dropped"));
        Assert.Empty(DegradationDetector.Detect(Record(85), Record(84)));
    }

    static ReportModel Model(Lang lang) => new()
    {
        Lang = lang, Scan = Record(72, Finding("storage.lowFree|C:", Severity.High), Finding("sec.defender.scanAge", Severity.Low, module: ModuleKind.Security)),
        TechnicianName = "טכנאי", CustomerName = "לקוח", TicketNumber = "T-1",
    };

    [Fact]
    public void Html_IsHebrewRtl_WithBrandAndFindings()
    {
        var html = HtmlReportWriter.Render(Model(Lang.He));
        Assert.Contains("dir=\"rtl\"", html);
        Assert.Contains("phonetruck.co.il", html);
        Assert.Contains("052-546-6304", html);
        Assert.Contains("כותרת storage.lowFree|C:", html);
        Assert.Contains("72", html);
    }

    [Fact]
    public void Html_EscapesUntrustedText()
    {
        var m = new ReportModel { Lang = Lang.En, Scan = Record(90), Notes = "<script>alert(1)</script>" };
        Assert.DoesNotContain("<script>alert(1)</script>", HtmlReportWriter.Render(m));
    }

    [Fact]
    public void Json_And_Csv_Exports()
    {
        var m = Model(Lang.En);
        var json = DataExport.ToJson(m);
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        Assert.Contains("storage.lowFree|C:", json);
        var csv = System.Text.Encoding.UTF8.GetString(DataExport.FindingsCsv(m));
        Assert.Contains("storage.lowFree|C:", csv);
    }

    [Fact]
    public void Pdf_IsGenerated()
    {
        var pdf = PdfReportWriter.Render(Model(Lang.He));
        Assert.True(pdf.Length > 1000);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
    }

    [Fact]
    public void LocalAdvisor_WorksOffline_InBothLanguages()
    {
        var r = Record(55, Finding("storage.lowFree|C:", Severity.High), Finding("sec.av.none", Severity.Critical, module: ModuleKind.Security));
        var he = LocalAdvisor.Advise(r, Lang.He);
        var en = LocalAdvisor.Advise(r, Lang.En);
        Assert.False(string.IsNullOrWhiteSpace(he));
        Assert.Contains("Title sec.av.none", en);
    }
}
