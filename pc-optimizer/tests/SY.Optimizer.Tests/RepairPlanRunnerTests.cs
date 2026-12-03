using SY.Optimizer.Core.Execution;
using SY.Optimizer.Core.Models;

namespace SY.Optimizer.Tests;

public class RepairPlanRunnerTests
{
    sealed class FakeExecutor : IActionExecutor
    {
        public List<string> Ran { get; } = new();
        public string? FailOn { get; init; }
        public Task<ActionResult> ExecuteAsync(ActionRequest r, CancellationToken ct)
        {
            Ran.Add(r.ActionId);
            return Task.FromResult(r.ActionId == FailOn ? ActionResult.Fail("boom") : ActionResult.Ok("ok", undo: "{}", freed: 100));
        }
        public Task<ActionResult> UndoAsync(string id, string state, CancellationToken ct) { Ran.Add("undo:" + id); return Task.FromResult(ActionResult.Ok()); }
    }

    sealed class MemJournal : IJournal
    {
        public List<JournalEntry> Items { get; } = new();
        public Task<long> AddAsync(JournalEntry e) { Items.Add(e); return Task.FromResult((long)Items.Count); }
        public Task MarkUndoneAsync(long id, DateTimeOffset when) => Task.CompletedTask;
        public Task<IReadOnlyList<JournalEntry>> ListAsync(int limit = 500) => Task.FromResult<IReadOnlyList<JournalEntry>>(Items);
    }

    static PlanItem Item(string id, params (string, string)[] p) => new(new ActionRequest(id, p.ToDictionary(x => x.Item1, x => x.Item2)));

    [Fact]
    public async Task InvalidItem_BlocksWholePlan_NothingRuns()
    {
        var ex = new FakeExecutor();
        var o = await new RepairPlanRunner(ex, new MemJournal()).RunAsync(new[] { Item("net.flushDns"), Item("evil.cmd") }, ScanMode.Pro, true, null, default);
        Assert.NotEmpty(o.ValidationErrors);
        Assert.Empty(ex.Ran);
    }

    [Fact]
    public async Task SignificantPlan_CreatesRestorePointFirst()
    {
        var ex = new FakeExecutor();
        var o = await new RepairPlanRunner(ex, new MemJournal()).RunAsync(new[] { Item("service.setStartType", ("name", "AdobeARMservice"), ("startType", "Manual")) }, ScanMode.Pro, true, null, default);
        Assert.Equal(new[] { "restorepoint.create", "service.setStartType" }, ex.Ran);
        Assert.True(o.AllSucceeded);
    }

    [Fact]
    public async Task StopsAtFirstFailure_AndJournalsIt()
    {
        var ex = new FakeExecutor { FailOn = "net.flushDns" };
        var j = new MemJournal();
        var o = await new RepairPlanRunner(ex, j).RunAsync(new[] { Item("net.flushDns"), Item("repair.spoolerRestart") }, ScanMode.Pro, false, null, default);
        Assert.True(o.StoppedOnFailure);
        Assert.Single(ex.Ran);
        Assert.Equal(ActionStatus.Failed, Assert.Single(j.Items).Status);
        Assert.False(string.IsNullOrEmpty(j.Items[0].Command));
    }

    [Fact]
    public async Task StopAfterCurrent_StopsBeforeNextAction()
    {
        var ex = new FakeExecutor();
        using var stop = new CancellationTokenSource(); stop.Cancel();
        var o = await new RepairPlanRunner(ex, new MemJournal()).RunAsync(new[] { Item("net.flushDns") }, ScanMode.Pro, false, null, default, stop.Token);
        Assert.True(o.Cancelled);
        Assert.Empty(ex.Ran);
    }

    [Fact]
    public async Task Undo_OnlyForReversibleSucceededEntries()
    {
        var ex = new FakeExecutor();
        var runner = new RepairPlanRunner(ex, new MemJournal());
        var irreversible = new JournalEntry { ActionId = "net.flushDns", Status = ActionStatus.Succeeded, UndoState = "{}", Reversibility = Reversibility.NotApplicable };
        Assert.Equal(ActionStatus.Failed, (await runner.UndoAsync(irreversible, default)).Status);
        var reversible = new JournalEntry { ActionId = "startup.disable", Status = ActionStatus.Succeeded, UndoState = "{}", Reversibility = Reversibility.Reversible };
        Assert.Equal(ActionStatus.Succeeded, (await runner.UndoAsync(reversible, default)).Status);
        Assert.True(reversible.Undone);
        Assert.False(reversible.CanUndo);
    }
}
