using System.Diagnostics;
using SY.Optimizer.Core.Models;
using SY.Optimizer.Core.Snapshot;
using SY.Optimizer.Windows.Infrastructure;
using SY.Optimizer.Windows.Native;

namespace SY.Optimizer.Windows.Collectors;

internal static class PerformanceCollector
{
    sealed record ProcSample(int Pid, string Name, TimeSpan Cpu, long Private, long WorkingSet, int Handles);

    public static async Task CollectAsync(SystemSnapshot s, ScanContext ctx)
    {
        var p = new PerformanceData { SampleSeconds = ctx.SampleSeconds, LogicalProcessors = Environment.ProcessorCount };
        s.Performance = p;

        // Optional counters (names are resolved by .NET with English fallback; any failure is reported as a gap).
        var disk = TryDiskCounters(s);
        var gpu = TryGpuCounters();

        var before = SnapshotProcesses();
        NativeMethods.GetSystemTimes(out var idle0, out var kernel0, out var user0);
        var sw = Stopwatch.StartNew();
        var diskSamples = new Dictionary<string, List<(double Active, double Latency, double Queue)>>();
        var gpuSamples = new List<double>();
        for (var i = 0; i < ctx.SampleSeconds; i++)
        {
            NativeMethods.GetSystemTimes(out var idleA, out var kernelA, out var userA);
            await Task.Delay(1000, ctx.Token);
            NativeMethods.GetSystemTimes(out var idleB, out var kernelB, out var userB);
            var total = (kernelB - kernelA) + (userB - userA);
            var busy = total - (idleB - idleA);
            p.CpuSeries.Add(total > 0 ? Math.Round(Math.Clamp(busy * 100.0 / total, 0, 100), 1) : 0);
            foreach (var (name, counters) in disk)
            {
                try
                {
                    if (!diskSamples.TryGetValue(name, out var l)) diskSamples[name] = l = new();
                    l.Add((Math.Min(100, counters.Active.NextValue()), counters.Latency.NextValue() * 1000.0, counters.Queue.NextValue()));
                }
                catch { }
            }
            if (gpu.Count > 0)
            {
                try { gpuSamples.Add(Math.Min(100, gpu.Sum(c => SafeNext(c)))); } catch { }
            }
            ctx.Progress?.Report(new ScanProgress(5 + i * 10 / Math.Max(1, ctx.SampleSeconds), new("מודד ביצועים…", "Measuring performance…")));
        }
        NativeMethods.GetSystemTimes(out var idle1, out var kernel1, out var user1);
        var elapsed = sw.Elapsed;
        var after = SnapshotProcesses();

        var tot = (kernel1 - kernel0) + (user1 - user0);
        p.CpuAverage = tot > 0 ? Math.Round((tot - (idle1 - idle0)) * 100.0 / tot, 1) : 0;
        p.CpuPeak = p.CpuSeries.Count > 0 ? p.CpuSeries.Max() : p.CpuAverage;

        foreach (var (name, list) in diskSamples.Where(kv => kv.Value.Count > 1))
        {
            var valid = list.Skip(1).ToList(); // first NextValue() of rate counters is always 0
            p.Disks.Add(new DiskPerf { Name = name, ActiveTimePercent = Math.Round(valid.Average(x => x.Active), 1), AvgResponseMs = Math.Round(valid.Average(x => x.Latency), 1), QueueLength = Math.Round(valid.Average(x => x.Queue), 2) });
        }
        if (gpuSamples.Count > 1) p.GpuPercent = Math.Round(gpuSamples.Skip(1).Average(), 1);
        else s.Gap(ModuleKind.Performance, "GPU", "מוני GPU אינם זמינים במחשב זה", "GPU counters are not available on this PC");
        foreach (var c in disk.Values) { c.Active.Dispose(); c.Latency.Dispose(); c.Queue.Dispose(); }
        foreach (var c in gpu) c.Dispose();

        var mem = new NativeMethods.MEMORYSTATUSEX { dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.MEMORYSTATUSEX>() };
        if (NativeMethods.GlobalMemoryStatusEx(ref mem))
        {
            p.TotalMemoryBytes = mem.ullTotalPhys;
            p.AvailableMemoryBytes = mem.ullAvailPhys;
            p.MemoryUsedPercent = Math.Round((mem.ullTotalPhys - mem.ullAvailPhys) * 100.0 / mem.ullTotalPhys, 1);
            p.CommitLimitBytes = mem.ullTotalPageFile;
            p.CommittedBytes = mem.ullTotalPageFile - mem.ullAvailPageFile;
        }

        // Per-process CPU and memory deltas
        var cpuCapacity = elapsed.TotalMilliseconds * Environment.ProcessorCount;
        var beforeMap = before.ToDictionary(x => x.Pid);
        var procs = new List<ProcessInfo>();
        foreach (var a in after)
        {
            if (a.Pid == 0) continue; // Idle
            var cpu = 0.0; long growth = 0;
            if (beforeMap.TryGetValue(a.Pid, out var b) && b.Name == a.Name)
            {
                cpu = (a.Cpu - b.Cpu).TotalMilliseconds / cpuCapacity * 100.0;
                growth = a.Private - b.Private;
            }
            procs.Add(new ProcessInfo { Pid = a.Pid, Name = a.Name, CpuPercent = Math.Round(Math.Max(0, cpu), 1), WorkingSetBytes = (ulong)Math.Max(0, a.WorkingSet), PrivateBytes = (ulong)Math.Max(0, a.Private), PrivateBytesGrowth = growth, HandleCount = a.Handles });
        }
        p.ProcessCount = procs.Count;
        p.HandleCount = procs.Sum(x => x.HandleCount);
        // Keep processes above 5% CPU or 5% of RAM, plus the top 15 by each metric for context.
        var memThreshold = p.TotalMemoryBytes * 0.05;
        var keep = procs.Where(x => x.CpuPercent >= 5 || x.WorkingSetBytes >= memThreshold)
            .Concat(procs.OrderByDescending(x => x.CpuPercent).Take(15))
            .Concat(procs.OrderByDescending(x => x.WorkingSetBytes).Take(15))
            .DistinctBy(x => x.Pid).ToList();
        foreach (var x in keep)
        {
            x.Path = NativeMethods.GetProcessPath(x.Pid);
            if (x.Path is not null)
            {
                try { var vi = FileVersionInfo.GetVersionInfo(x.Path); x.Company = vi.CompanyName; x.Description = vi.FileDescription; } catch { }
                var (state, signer) = Authenticode.Check(x.Path);
                x.Signature = state; x.Signer = signer;
            }
        }
        p.TopProcesses = keep.OrderByDescending(x => x.CpuPercent).ThenByDescending(x => x.WorkingSetBytes).ToList();
    }

    static float SafeNext(PerformanceCounter c) { try { return c.NextValue(); } catch { return 0; } }

    static List<ProcSample> SnapshotProcesses()
    {
        var list = new List<ProcSample>();
        foreach (var pr in Process.GetProcesses())
        {
            try
            {
                TimeSpan cpu;
                try { cpu = pr.TotalProcessorTime; } catch { cpu = TimeSpan.Zero; }
                list.Add(new ProcSample(pr.Id, pr.ProcessName, cpu, pr.PrivateMemorySize64, pr.WorkingSet64, pr.HandleCount));
            }
            catch { }
            finally { pr.Dispose(); }
        }
        return list;
    }

    static Dictionary<string, (PerformanceCounter Active, PerformanceCounter Latency, PerformanceCounter Queue)> TryDiskCounters(SystemSnapshot s)
    {
        var d = new Dictionary<string, (PerformanceCounter, PerformanceCounter, PerformanceCounter)>();
        try
        {
            var cat = new PerformanceCounterCategory("PhysicalDisk");
            foreach (var inst in cat.GetInstanceNames().Where(n => n != "_Total"))
            {
                var a = new PerformanceCounter("PhysicalDisk", "% Disk Time", inst, true);
                var l = new PerformanceCounter("PhysicalDisk", "Avg. Disk sec/Transfer", inst, true);
                var q = new PerformanceCounter("PhysicalDisk", "Current Disk Queue Length", inst, true);
                a.NextValue(); l.NextValue(); q.NextValue();
                d[inst] = (a, l, q);
            }
        }
        catch (Exception ex)
        {
            s.Gap(ModuleKind.Performance, "Disk counters", $"מוני הדיסק אינם זמינים ({ex.GetType().Name})", $"Disk performance counters unavailable ({ex.GetType().Name})");
        }
        return d;
    }

    static List<PerformanceCounter> TryGpuCounters()
    {
        var list = new List<PerformanceCounter>();
        try
        {
            if (!PerformanceCounterCategory.Exists("GPU Engine")) return list;
            var cat = new PerformanceCounterCategory("GPU Engine");
            foreach (var inst in cat.GetInstanceNames().Where(n => n.EndsWith("engtype_3D", StringComparison.OrdinalIgnoreCase)))
            {
                var c = new PerformanceCounter("GPU Engine", "Utilization Percentage", inst, true);
                c.NextValue();
                list.Add(c);
            }
        }
        catch { foreach (var c in list) c.Dispose(); list.Clear(); }
        return list;
    }
}
