using System.Globalization;
using System.Xml.Linq;
using Microsoft.Win32;
using SY.Optimizer.Core.Models;
using SY.Optimizer.Core.Snapshot;
using SY.Optimizer.Windows.Infrastructure;

namespace SY.Optimizer.Windows.Collectors;

internal static class HardwareCollector
{
    public static async Task CollectAsync(SystemSnapshot s, ScanContext ctx)
    {
        var h = new HardwareData();
        s.Hardware = h;
        Try(s, "CPU", () =>
        {
            var cpu = Wmi.Query("SELECT Name, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed, CurrentClockSpeed FROM Win32_Processor");
            if (cpu.Count == 0) return;
            h.CpuName = cpu[0].S("Name"); h.CpuCores = cpu.Sum(c => c.I("NumberOfCores") ?? 0); h.CpuThreads = cpu.Sum(c => c.I("NumberOfLogicalProcessors") ?? 0);
            h.CpuMaxClockMhz = cpu[0].I("MaxClockSpeed"); h.CpuCurrentClockMhz = cpu[0].I("CurrentClockSpeed");
        });
        Try(s, "Board/BIOS", () =>
        {
            var bb = Wmi.Query("SELECT Manufacturer, Product FROM Win32_BaseBoard").FirstOrDefault();
            h.BaseboardManufacturer = bb?.S("Manufacturer"); h.BaseboardProduct = bb?.S("Product");
            var bios = Wmi.Query("SELECT Manufacturer, SMBIOSBIOSVersion, ReleaseDate FROM Win32_BIOS").FirstOrDefault();
            h.BiosVendor = bios?.S("Manufacturer"); h.BiosVersion = bios?.S("SMBIOSBIOSVersion"); h.BiosDate = bios?.D("ReleaseDate");
            if (Env.Reg(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control", "PEFirmwareType") is int fw) h.IsUefi = fw == 2;
        });
        Try(s, "Memory", () =>
        {
            foreach (var m in Wmi.Query("SELECT DeviceLocator, Capacity, Speed, ConfiguredClockSpeed, Manufacturer, PartNumber, FormFactor FROM Win32_PhysicalMemory"))
                h.Memory.Add(new MemoryModule(m.S("DeviceLocator"), m.U("Capacity") ?? 0, m.I("ConfiguredClockSpeed") is > 0 and var cs ? cs : m.I("Speed"), m.S("Manufacturer"), m.S("PartNumber"),
                    m.I("FormFactor") switch { 8 => "DIMM", 12 => "SODIMM", 13 => "SRIMM", 0 => null, _ => "Other" }));
            var arrays = Wmi.Query("SELECT MemoryDevices, MaxCapacityEx, MaxCapacity, Use FROM Win32_PhysicalMemoryArray").Where(a => a.I("Use") == 3).ToList();
            if (arrays.Count > 0)
            {
                h.MemorySlotsTotal = arrays.Sum(a => a.I("MemoryDevices") ?? 0);
                var kb = arrays.Sum(a => (decimal)(a.U("MaxCapacityEx") is > 0 and var ex ? ex : a.U("MaxCapacity") ?? 0));
                h.MemoryMaxCapacityBytes = kb > 0 ? (ulong)(kb * 1024) : null;
            }
        });
        Try(s, "GPU", () =>
        {
            foreach (var g in Wmi.Query("SELECT Name, DriverVersion, DriverDate, AdapterRAM, Status, PNPDeviceID FROM Win32_VideoController"))
            {
                var name = g.S("Name") ?? "GPU";
                h.Gpus.Add(new GpuInfo(name, g.S("DriverVersion"), g.D("DriverDate"), GpuMemory(name) ?? (g.U("AdapterRAM") is > 0 and var r ? r : null), g.S("Status")));
            }
        });
        Try(s, "Temperatures", () =>
        {
            if (!s.IsElevated) { s.Gap(ModuleKind.Hardware, "Temperatures", "קריאת חיישני טמפרטורה (ACPI) דורשת הרשאות מנהל", "Reading ACPI temperature sensors requires administrator rights"); return; }
            foreach (var t in Wmi.Query(@"root\wmi", "SELECT InstanceName, CurrentTemperature FROM MSAcpi_ThermalZoneTemperature"))
            {
                var c = (t.U("CurrentTemperature") ?? 0) / 10.0 - 273.15;
                if (c is > 5 and < 115) h.Temperatures.Add(new TemperatureReading(ShortZone(t.S("InstanceName")), Math.Round(c, 1), "ACPI thermal zone"));
            }
        });
        foreach (var d in s.Storage?.PhysicalDisks ?? new())
            if (d.TemperatureC is { } dt) h.Temperatures.Add(new TemperatureReading(d.Model, dt, "Storage reliability counter"));
        if (h.Temperatures.Count == 0)
            s.Gap(ModuleKind.Hardware, "CPU temperature", "טמפרטורת מעבד – נתון לא זמין: Windows אינו חושף חיישן מעבד ללא מנהל התקן ייעודי של היצרן", "CPU temperature – not available: Windows does not expose CPU sensors without a vendor-specific driver");

        await BatteryAsync(s, h, ctx);
        Try(s, "Devices", () =>
        {
            foreach (var d in Wmi.Query("SELECT Name, PNPDeviceID, PNPClass, ConfigManagerErrorCode, Status, Present FROM Win32_PnPEntity"))
            {
                var code = d.I("ConfigManagerErrorCode") ?? 0;
                var id = d.S("PNPDeviceID");
                if (code != 0 && code != 22 && d.B("Present") != false) // 22 = disabled by user: not a fault
                    h.ProblemDevices.Add(new DeviceInfo(d.S("Name") ?? id ?? "?", id, d.S("PNPClass"), code, d.S("Status")));
                if (id is not null && id.StartsWith("USB\\", StringComparison.OrdinalIgnoreCase) && d.S("PNPClass") is not ("USB" or null) && d.B("Present") != false)
                    h.UsbDevices.Add(new DeviceInfo(d.S("Name") ?? id, id, d.S("PNPClass"), code == 0 ? null : code, d.S("Status")));
            }
        });
    }

    static void Try(SystemSnapshot s, string item, Action a)
    {
        try { a(); }
        catch (Exception ex) { s.Gap(ModuleKind.Hardware, item, $"{item}: נתון לא זמין ({ex.GetType().Name})", $"{item}: not available ({ex.GetType().Name})"); }
    }

    static string ShortZone(string? inst) => inst is null ? "Thermal zone" : inst.Split('\\').Last().Replace("_0", "");

    /// <summary>Win32_VideoController.AdapterRAM is a 32-bit field (caps at 4 GB); the driver class key holds the real 64-bit size.</summary>
    static ulong? GpuMemory(string name)
    {
        try
        {
            using var cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (cls is null) return null;
            foreach (var sub in cls.GetSubKeyNames().Where(n => n.Length == 4 && n.All(char.IsDigit)))
            {
                using var k = cls.OpenSubKey(sub);
                if (k?.GetValue("DriverDesc") as string != name) continue;
                return k.GetValue("HardwareInformation.qwMemorySize") switch { long l when l > 0 => (ulong)l, byte[] b when b.Length >= 8 => BitConverter.ToUInt64(b), int i when i > 0 => (ulong)(uint)i, byte[] b4 when b4.Length >= 4 => BitConverter.ToUInt32(b4), _ => null };
            }
        }
        catch { }
        return null;
    }

    static async Task BatteryAsync(SystemSnapshot s, HardwareData h, ScanContext ctx)
    {
        List<System.Management.ManagementBaseObject> bat;
        try { bat = Wmi.Query("SELECT Name, Chemistry, EstimatedChargeRemaining, BatteryStatus FROM Win32_Battery"); }
        catch { bat = new(); }
        if (bat.Count == 0) { if (s.Machine.IsLaptop == true) s.Gap(ModuleKind.Hardware, "Battery", "סוללה לא זוהתה", "No battery detected"); return; }
        var b = new BatteryInfo
        {
            Present = true, Name = bat[0].S("Name"), ChargePercent = bat[0].I("EstimatedChargeRemaining"),
            Chemistry = bat[0].I("Chemistry") switch { 3 => "Lead Acid", 4 => "NiCd", 5 => "NiMH", 6 => "Li-ion", 7 => "Zinc air", 8 => "Li-Polymer", _ => null },
            Status = bat[0].I("BatteryStatus") switch { 1 => "Discharging", 2 => "AC", 3 => "Fully charged", 4 => "Low", 5 => "Critical", 6 => "Charging", 7 => "Charging (high)", 8 => "Charging (low)", 9 => "Charging (critical)", 11 => "Partially charged", _ => null },
        };
        try
        {
            var st = Wmi.Query(@"root\wmi", "SELECT DesignedCapacity FROM BatteryStaticData").FirstOrDefault();
            var full = Wmi.Query(@"root\wmi", "SELECT FullChargedCapacity FROM BatteryFullChargedCapacity").FirstOrDefault();
            var cyc = Wmi.Query(@"root\wmi", "SELECT CycleCount FROM BatteryCycleCount").FirstOrDefault();
            b.DesignCapacityMWh = st?.U("DesignedCapacity") is > 0 and var dc ? (uint)dc : null;
            b.FullChargeCapacityMWh = full?.U("FullChargedCapacity") is > 0 and var fc ? (uint)fc : null;
            b.CycleCount = cyc?.U("CycleCount") is > 0 and var cc ? (uint)cc : null;
            b.Source = "WMI root\\wmi";
        }
        catch { }
        if (b.DesignCapacityMWh is null || b.FullChargeCapacityMWh is null)
        {
            // Fallback: powercfg battery report (XML is language-independent). Written to our temp file and deleted.
            var file = Path.Combine(Path.GetTempPath(), $"sy-battery-{Guid.NewGuid():N}.xml");
            try
            {
                var r = await ProcessRunner.RunAsync(ProcessRunner.System32("powercfg.exe"), new[] { "/batteryreport", "/xml", "/output", file }, TimeSpan.FromSeconds(30), ctx.Token);
                if (File.Exists(file))
                {
                    var doc = XDocument.Load(file);
                    var batEl = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "Battery");
                    uint? Val(string n) => batEl?.Elements().FirstOrDefault(e => e.Name.LocalName == n) is { } e && uint.TryParse(e.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) && v > 0 ? v : null;
                    b.DesignCapacityMWh ??= Val("DesignCapacity"); b.FullChargeCapacityMWh ??= Val("FullChargeCapacity"); b.CycleCount ??= Val("CycleCount");
                    b.Source = "powercfg /batteryreport";
                }
            }
            catch (OperationCanceledException) { throw; }
            catch { }
            finally { try { File.Delete(file); } catch { } }
        }
        if (b.DesignCapacityMWh is null) s.Gap(ModuleKind.Hardware, "Battery capacity", "קיבולת התכנון של הסוללה – נתון לא זמין", "Battery design capacity – not available");
        if (b.CycleCount is null) s.Gap(ModuleKind.Hardware, "Battery cycles", "מספר מחזורי טעינה – נתון לא זמין (לא כל היצרנים מדווחים)", "Charge cycle count – not available (not all vendors report it)");
        h.Battery = b;
    }
}
