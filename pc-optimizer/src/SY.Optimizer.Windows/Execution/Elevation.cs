using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using SY.Optimizer.Core.Execution;
using SY.Optimizer.Core.Models;
using SY.Optimizer.Windows.Infrastructure;

namespace SY.Optimizer.Windows.Execution;

internal sealed record WorkerRequest(string Op, string ActionId, Dictionary<string, string>? Parameters, ScanMode Mode, string? UndoState);

/// <summary>
/// Admin rights are requested only when an approved action needs them: the app launches a copy of itself elevated (UAC prompt)
/// that serves requests over a named pipe. The worker accepts exactly one client – the process that started it (verified by PID) –
/// re-validates every request against the action allow-list, and exits when the app closes.
/// </summary>
public sealed class ElevatedClient : IAsyncDisposable
{
    internal static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() } };
    readonly NamedPipeClientStream _pipe;
    readonly StreamReader _reader;
    readonly StreamWriter _writer;
    readonly SemaphoreSlim _gate = new(1, 1);
    readonly Process _worker;

    ElevatedClient(NamedPipeClientStream pipe, Process worker)
    {
        _pipe = pipe; _worker = worker;
        _reader = new StreamReader(pipe, new UTF8Encoding(false));
        _writer = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true };
    }

    public bool IsAlive => _pipe.IsConnected && !_worker.HasExited;

    /// <summary>Starts the elevated worker. Throws <see cref="OperationCanceledException"/> if the user declines the UAC prompt.</summary>
    public static async Task<ElevatedClient> StartAsync(CancellationToken ct)
    {
        var pipeName = "SYOptimizer-" + Guid.NewGuid().ToString("N");
        var exe = Environment.ProcessPath ?? throw new InvalidOperationException("Process path unknown.");
        Process worker;
        try
        {
            worker = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, Verb = "runas", Arguments = $"--elevated-worker {pipeName} {Environment.ProcessId}", WindowStyle = ProcessWindowStyle.Hidden })
                     ?? throw new InvalidOperationException("Worker did not start.");
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { throw new OperationCanceledException("The administrator permission request (UAC) was declined."); }

        var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(60));
        await pipe.ConnectAsync(cts.Token);
        if (!GetNamedPipeServerProcessId(pipe.SafePipeHandle.DangerousGetHandle(), out var serverPid) || serverPid != worker.Id)
        {
            pipe.Dispose();
            throw new UnauthorizedAccessException("Unexpected process on the elevation pipe.");
        }
        return new ElevatedClient(pipe, worker);
    }

    public Task<ActionResult> ExecuteAsync(ActionRequest r, ScanMode mode, CancellationToken ct) => SendAsync(new WorkerRequest("exec", r.ActionId, r.Parameters.ToDictionary(), mode, null), ct);
    public Task<ActionResult> UndoAsync(string actionId, string undo, CancellationToken ct) => SendAsync(new WorkerRequest("undo", actionId, null, ScanMode.Pro, undo), ct);

    async Task<ActionResult> SendAsync(WorkerRequest req, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (!IsAlive) return ActionResult.Fail("The administrator worker is no longer running.");
            await _writer.WriteLineAsync(JsonSerializer.Serialize(req, Json).AsMemory(), ct);
            var line = await _reader.ReadLineAsync(ct);
            return line is null ? ActionResult.Fail("The administrator worker closed unexpectedly.") : JsonSerializer.Deserialize<ActionResult>(line, Json)!;
        }
        finally { _gate.Release(); }
    }

    public async ValueTask DisposeAsync()
    {
        try { if (_pipe.IsConnected) await _writer.WriteLineAsync(JsonSerializer.Serialize(new WorkerRequest("bye", "", null, ScanMode.Quick, null), Json)); } catch { }
        _pipe.Dispose();
        _worker.Dispose();
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetNamedPipeServerProcessId(IntPtr pipe, out int serverProcessId);
}

public static class ElevatedWorker
{
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetNamedPipeClientProcessId(IntPtr pipe, out int clientProcessId);

    /// <summary>Entry point for "--elevated-worker &lt;pipe&gt; &lt;parentPid&gt;". Returns the process exit code.</summary>
    public static async Task<int> RunAsync(string[] args)
    {
        if (args.Length < 3 || !args[1].StartsWith("SYOptimizer-", StringComparison.Ordinal) || !int.TryParse(args[2], out var parentPid)) return 2;
        if (!Env.IsElevated) return 3;
        Process parent;
        try { parent = Process.GetProcessById(parentPid); } catch { return 4; }

        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null), PipeAccessRights.ReadWrite, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User!, PipeAccessRights.FullControl, AccessControlType.Allow));
        await using var server = NamedPipeServerStreamAcl.Create(args[1], PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance, 0, 0, security);

        using var life = new CancellationTokenSource();
        _ = Task.Run(async () => { try { await parent.WaitForExitAsync(life.Token); } catch { } life.Cancel(); });
        using (var connectTimeout = CancellationTokenSource.CreateLinkedTokenSource(life.Token))
        {
            connectTimeout.CancelAfter(TimeSpan.FromSeconds(60));
            try { await server.WaitForConnectionAsync(connectTimeout.Token); } catch (OperationCanceledException) { return 5; }
        }
        if (!GetNamedPipeClientProcessId(server.SafePipeHandle.DangerousGetHandle(), out var clientPid) || clientPid != parentPid) { Log.Warn($"Rejected pipe client PID {clientPid}"); return 6; }

        var reader = new StreamReader(server, new UTF8Encoding(false));
        var writer = new StreamWriter(server, new UTF8Encoding(false)) { AutoFlush = true };
        Log.Info("Elevated worker connected.");
        while (!life.IsCancellationRequested && server.IsConnected)
        {
            string? line;
            try { line = await reader.ReadLineAsync(life.Token); } catch { break; }
            if (line is null) break;
            ActionResult result;
            try
            {
                var req = JsonSerializer.Deserialize<WorkerRequest>(line, ElevatedClient.Json)!;
                if (req.Op == "bye") break;
                var exec = new WindowsActionExecutor(req.Mode, elevate: null); // re-validates against the allow-list
                result = req.Op switch
                {
                    "exec" => await exec.ExecuteAsync(new ActionRequest(req.ActionId, req.Parameters ?? new()), life.Token),
                    "undo" when req.UndoState is not null => await exec.UndoAsync(req.ActionId, req.UndoState, life.Token),
                    _ => ActionResult.Fail("Unknown request."),
                };
            }
            catch (Exception ex) { result = ActionResult.Fail($"{ex.GetType().Name}: {ex.Message}"); }
            try { await writer.WriteLineAsync(JsonSerializer.Serialize(result, ElevatedClient.Json)); } catch { break; }
        }
        Log.Info("Elevated worker exiting.");
        return 0;
    }
}
