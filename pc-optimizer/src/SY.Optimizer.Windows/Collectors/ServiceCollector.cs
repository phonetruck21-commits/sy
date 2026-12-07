using System.Diagnostics;
using SY.Optimizer.Core.Models;
using SY.Optimizer.Core.Snapshot;
using SY.Optimizer.Windows.Infrastructure;

namespace SY.Optimizer.Windows.Collectors;

internal static class ServiceCollector
{
    public static void Collect(SystemSnapshot s, ScanContext ctx)
    {
        try
        {
            var list = new List<ServiceInfo>();
            foreach (var o in Wmi.Query("SELECT Name, DisplayName, State, StartMode, PathName, DelayedAutoStart FROM Win32_Service"))
            {
                var path = o.S("PathName");
                var exe = Env.ExtractExecutable(path);
                string? company = null;
                if (exe is not null && File.Exists(exe)) { try { company = FileVersionInfo.GetVersionInfo(exe).CompanyName; } catch { } }
                list.Add(new ServiceInfo
                {
                    Name = o.S("Name") ?? "", DisplayName = o.S("DisplayName") ?? "", State = o.S("State") ?? "", StartMode = o.S("StartMode") ?? "",
                    DelayedAutoStart = o.B("DelayedAutoStart") == true, PathName = path, ExecutablePath = exe, Company = company,
                    IsMicrosoft = company?.Contains("Microsoft", StringComparison.OrdinalIgnoreCase) == true,
                });
            }
            s.Services = list;
        }
        catch (Exception ex) { s.Gap(ModuleKind.Startup, "Services", $"לא ניתן היה לקרוא שירותים: {ex.Message}", $"Could not read services: {ex.Message}"); }
    }
}
