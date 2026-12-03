using Microsoft.Win32;
using SY.Optimizer.Core.Models;
using SY.Optimizer.Core.Snapshot;
using SY.Optimizer.Windows.Infrastructure;

namespace SY.Optimizer.Windows.Collectors;

internal static class MachineCollector
{
    static readonly int[] PortableChassis = { 8, 9, 10, 11, 12, 14, 18, 21, 30, 31, 32 };

    public static void Collect(SystemSnapshot s, ScanContext ctx)
    {
        var m = s.Machine;
        m.ComputerName = Environment.MachineName;
        m.UserName = Environment.UserName;
        try
        {
            var cs = Wmi.Query("SELECT Manufacturer, Model, SystemSKUNumber, PCSystemType FROM Win32_ComputerSystem").FirstOrDefault();
            if (cs is not null)
            {
                m.Manufacturer = cs.S("Manufacturer"); m.Model = cs.S("Model"); m.SystemSku = cs.S("SystemSKUNumber");
                if (cs.I("PCSystemType") == 2) m.IsLaptop = true;
            }
            var os = Wmi.Query("SELECT Caption, Version, BuildNumber, OSArchitecture, InstallDate, LastBootUpTime, OSLanguage FROM Win32_OperatingSystem").FirstOrDefault();
            if (os is not null)
            {
                m.OsCaption = os.S("Caption"); m.OsVersion = os.S("Version"); m.OsBuild = os.S("BuildNumber"); m.Architecture = os.S("OSArchitecture");
                if (os.D("InstallDate") is { } inst) m.InstallDate = inst;
                if (os.D("LastBootUpTime") is { } boot) { m.LastBoot = boot; m.Uptime = DateTime.Now - boot; }
            }
            var chassis = Wmi.Query("SELECT ChassisTypes FROM Win32_SystemEnclosure").FirstOrDefault()?.P("ChassisTypes") as ushort[];
            if (chassis is { Length: > 0 })
            {
                m.ChassisType = string.Join(",", chassis);
                if (chassis.Any(c => PortableChassis.Contains(c))) m.IsLaptop = true;
                else m.IsLaptop ??= false;
            }
        }
        catch (Exception ex) { s.Gap(ModuleKind.System, "WMI", $"שגיאת WMI: {ex.Message}", $"WMI error: {ex.Message}"); }

        m.IsSurface = (m.Manufacturer?.Contains("Microsoft", StringComparison.OrdinalIgnoreCase) == true) && (m.Model?.Contains("Surface", StringComparison.OrdinalIgnoreCase) == true);
        m.OsDisplayVersion = Env.Reg(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "DisplayVersion") as string;
        if (Env.Reg(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "UBR") is int ubr && m.OsBuild is not null) m.OsVersion = $"{m.OsVersion}.{ubr}";
        // Windows 11 still reports "Windows 10" in some registry fields; the build number decides.
        if (int.TryParse(m.OsBuild, out var b) && b >= 22000 && m.OsCaption?.Contains("Windows 10") == true) m.OsCaption = m.OsCaption.Replace("Windows 10", "Windows 11");
        m.UiLanguage = System.Globalization.CultureInfo.InstalledUICulture.Name;
        if (string.IsNullOrEmpty(m.Architecture)) m.Architecture = System.Runtime.InteropServices.RuntimeInformation.OSArchitecture.ToString();

        if (Env.RegKeyExists(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending")) m.PendingRebootReasons.Add("Component Based Servicing");
        if (Env.RegKeyExists(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired")) m.PendingRebootReasons.Add("Windows Update");
        m.PendingReboot = m.PendingRebootReasons.Count > 0;
        if (Env.Reg(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager", "PendingFileRenameOperations") is string[] { Length: > 0 }) m.PendingRebootReasons.Add("PendingFileRenameOperations");
    }
}
