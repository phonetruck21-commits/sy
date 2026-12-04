using System.Text;
using System.Text.Json;
using SY.Optimizer.Core.Execution;
using SY.Optimizer.Windows.Infrastructure;

namespace SY.Optimizer.Windows.Execution;

public sealed record ScheduledScan(string Name, string Frequency, string? State, DateTime? NextRun, DateTime? LastRun, int? LastResult);

internal sealed record TaskUndo(string TaskName, string Xml);

/// <summary>Creates scan-only scheduled tasks under "\SY PC Optimizer\". Tasks run the CLI with --scheduled, which never applies fixes.</summary>
public static class TaskSchedulerService
{
    public const string Folder = "SY PC Optimizer";

    public static string CliPath => Path.Combine(AppContext.BaseDirectory, "SYOptimizerCli.exe");

    static string TaskName(string frequency) => $@"{Folder}\{frequency}";

    public static async Task<ActionResult> CreateAsync(string frequency, string time, string mode, CancellationToken ct)
    {
        if (!File.Exists(CliPath)) return ActionResult.Fail($"SYOptimizerCli.exe was not found next to the application ({AppContext.BaseDirectory}).");
        if (AppContext.BaseDirectory.Length > 2 && new DriveInfo(AppContext.BaseDirectory[..1]).DriveType == DriveType.Removable)
            return ActionResult.Fail("The program is running from a removable drive. Scheduled scans need the program installed on this computer (use the installer).");
        var tr = $"\"{CliPath}\" scan --mode {mode.ToLowerInvariant()} --scheduled";
        var args = new List<string> { "/Create", "/TN", TaskName(frequency), "/TR", tr, "/SC", frequency, "/ST", time, "/RL", "LIMITED", "/F" };
        if (frequency == "WEEKLY") args.AddRange(new[] { "/D", "SUN" });
        if (frequency == "MONTHLY") args.AddRange(new[] { "/D", "1" });
        var r = await ProcessRunner.RunAsync(ProcessRunner.System32("schtasks.exe"), args, TimeSpan.FromMinutes(1), ct);
        return r.ExitCode == 0 ? ActionResult.Ok($"Scheduled task {TaskName(frequency)} created ({frequency} at {time}, scan only).", TaskName(frequency)) : ActionResult.Fail((r.StdErr + r.StdOut).Trim(), exit: r.ExitCode);
    }

    public static async Task<ActionResult> DeleteAsync(string taskName, CancellationToken ct)
    {
        if (!taskName.StartsWith(Folder + "\\", StringComparison.Ordinal) || taskName.Contains("..")) return ActionResult.Fail("Only this product's tasks can be deleted.");
        var r = await ProcessRunner.RunAsync(ProcessRunner.System32("schtasks.exe"), new[] { "/Delete", "/TN", taskName, "/F" }, TimeSpan.FromMinutes(1), ct);
        return r.ExitCode == 0 ? ActionResult.Ok($"Scheduled task {taskName} deleted.") : ActionResult.Fail((r.StdErr + r.StdOut).Trim(), exit: r.ExitCode);
    }

    public static async Task<ActionResult> DeleteWithBackupAsync(string frequency, CancellationToken ct)
    {
        var tn = TaskName(frequency);
        var q = await ProcessRunner.RunAsync(ProcessRunner.System32("schtasks.exe"), new[] { "/Query", "/TN", tn, "/XML" }, TimeSpan.FromMinutes(1), ct, Encoding.UTF8);
        if (q.ExitCode != 0) return ActionResult.Fail("The scheduled task does not exist.", exit: q.ExitCode);
        var del = await DeleteAsync(tn, ct);
        return del.Status == ActionStatus.Succeeded ? del with { UndoState = JsonSerializer.Serialize(new TaskUndo(tn, q.StdOut)) } : del;
    }

    internal static async Task<ActionResult> RestoreXmlAsync(TaskUndo u, CancellationToken ct)
    {
        if (!u.TaskName.StartsWith(Folder + "\\", StringComparison.Ordinal)) return ActionResult.Fail("Invalid task.");
        var file = Path.Combine(Path.GetTempPath(), $"sy-task-{Guid.NewGuid():N}.xml");
        try
        {
            await File.WriteAllTextAsync(file, u.Xml, Encoding.Unicode, ct);
            var r = await ProcessRunner.RunAsync(ProcessRunner.System32("schtasks.exe"), new[] { "/Create", "/TN", u.TaskName, "/XML", file, "/F" }, TimeSpan.FromMinutes(1), ct);
            return r.ExitCode == 0 ? ActionResult.Ok($"Scheduled task {u.TaskName} restored.") : ActionResult.Fail((r.StdErr + r.StdOut).Trim(), exit: r.ExitCode);
        }
        finally { try { File.Delete(file); } catch { } }
    }

    public static async Task<List<ScheduledScan>> ListAsync(CancellationToken ct)
    {
        var script = $$"""
            Get-ScheduledTask -TaskPath {{PowerShell.Quote("\\" + Folder + "\\")}} -ErrorAction SilentlyContinue | ForEach-Object { $i = $_ | Get-ScheduledTaskInfo
              [pscustomobject]@{ Name=$_.TaskName; State=[string]$_.State; Next=$(if ($i.NextRunTime) { $i.NextRunTime.ToString('o') }); Last=$(if ($i.LastRunTime -and $i.LastRunTime.Year -gt 2000) { $i.LastRunTime.ToString('o') }); Result=$i.LastTaskResult } } | ConvertTo-Json -Compress
            """;
        var json = await PowerShell.JsonAsync(script, TimeSpan.FromSeconds(30), ct);
        return PowerShell.Items(json).Select(e => new ScheduledScan(e.Str("Name") ?? "", e.Str("Name") ?? "", e.Str("State"),
            DateTime.TryParse(e.Str("Next"), out var n) ? n : null, DateTime.TryParse(e.Str("Last"), out var l) ? l : null, (int?)e.Long("Result"))).ToList();
    }
}
