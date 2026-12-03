using System.Runtime.InteropServices;
using SY.Optimizer.Windows.Native;

namespace SY.Optimizer.Windows;

/// <summary>Lightweight real-time CPU and memory sampler (language-independent native APIs, no performance-counter names).</summary>
public sealed class LiveMetrics
{
    long _idle, _kernel, _user;
    bool _primed;

    public (double CpuPercent, double MemoryPercent, ulong MemoryUsedBytes, ulong MemoryTotalBytes) Sample()
    {
        double cpu = 0;
        if (NativeMethods.GetSystemTimes(out var idle, out var kernel, out var user))
        {
            if (_primed)
            {
                var total = (kernel - _kernel) + (user - _user);
                var busy = total - (idle - _idle);
                cpu = total > 0 ? Math.Clamp(busy * 100.0 / total, 0, 100) : 0;
            }
            (_idle, _kernel, _user, _primed) = (idle, kernel, user, true);
        }
        var m = new NativeMethods.MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<NativeMethods.MEMORYSTATUSEX>() };
        if (!NativeMethods.GlobalMemoryStatusEx(ref m)) return (cpu, 0, 0, 0);
        var used = m.ullTotalPhys - m.ullAvailPhys;
        return (Math.Round(cpu, 1), m.ullTotalPhys > 0 ? Math.Round(used * 100.0 / m.ullTotalPhys, 1) : 0, used, m.ullTotalPhys);
    }
}
