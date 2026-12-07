using SY.Optimizer.Core.Diagnostics;
using SY.Optimizer.Core.Models;
using SY.Optimizer.Core.Snapshot;

namespace SY.Optimizer.Core.History;

public sealed record SummaryLine(Bi Label, string Value);

public static class MachineSummary
{
    public static List<SummaryLine> From(SystemSnapshot s)
    {
        var m = s.Machine; var h = s.Hardware; var na = Labels.NotAvailable.He;
        var list = new List<SummaryLine>
        {
            new(new("יצרן ודגם", "Manufacturer & model"), Join(m.Manufacturer, m.Model) ?? na),
            new(new("מערכת הפעלה", "Operating system"), Join(m.OsCaption, m.OsDisplayVersion, m.OsBuild is null ? null : $"build {m.OsBuild}", m.Architecture) ?? na),
            new(new("מעבד", "Processor"), h?.CpuName is null ? na : $"{h.CpuName} ({h.CpuCores}C/{h.CpuThreads}T)"),
            new(new("זיכרון RAM", "Memory"), s.Performance is { TotalMemoryBytes: > 0 } p ? Fmt.Bytes(p.TotalMemoryBytes) + (h?.Memory.Count > 0 ? $" ({h.Memory.Count} × {Fmt.Bytes(h.Memory[0].CapacityBytes)}{(h.Memory[0].SpeedMhz is int sp ? $" @{sp}MHz" : "")})" : "") : na),
            new(new("לוח אם", "Motherboard"), Join(h?.BaseboardManufacturer, h?.BaseboardProduct) ?? na),
            new(new("BIOS/UEFI", "BIOS/UEFI"), Join(h?.BiosVendor, h?.BiosVersion, h?.BiosDate is { } bd ? Fmt.Date(bd) : null, h?.IsUefi == true ? "UEFI" : h?.IsUefi == false ? "Legacy" : null) ?? na),
            new(new("כרטיס מסך", "Graphics"), h?.Gpus.Count > 0 ? string.Join(" | ", h.Gpus.Select(g => g.Name)) : na),
        };
        foreach (var d in s.Storage?.PhysicalDisks ?? new())
            list.Add(new(new("כונן", "Drive"), $"{d.Model} · {Fmt.Bytes(d.SizeBytes)} · {d.MediaType}/{d.BusType} · {(d.HealthStatus ?? na)}"));
        if (h?.Battery is { Present: true } b)
            list.Add(new(new("סוללה", "Battery"), b.HealthPercent is { } hp ? $"{Fmt.Pct(hp)} ({b.FullChargeCapacityMWh:N0}/{b.DesignCapacityMWh:N0} mWh, {b.CycleCount?.ToString() ?? "?"} cycles)" : na));
        if (s.Machine.Uptime is { } up) list.Add(new(new("זמן פעולה מאז אתחול", "Uptime"), Fmt.Duration(up)));
        return list;
    }

    static string? Join(params string?[] parts)
    {
        var p = parts.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!.Trim()).ToArray();
        return p.Length == 0 ? null : string.Join(" · ", p);
    }
}
