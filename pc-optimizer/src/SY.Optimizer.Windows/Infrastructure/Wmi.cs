using System.Management;

namespace SY.Optimizer.Windows.Infrastructure;

internal static class Wmi
{
    public const string Cimv2 = @"root\cimv2";

    public static List<ManagementBaseObject> Query(string scope, string wql, int timeoutSeconds = 30)
    {
        var options = new System.Management.EnumerationOptions { Timeout = TimeSpan.FromSeconds(timeoutSeconds), ReturnImmediately = true, Rewindable = false };
        using var searcher = new ManagementObjectSearcher(new ManagementScope(scope), new ObjectQuery(wql), options);
        var list = new List<ManagementBaseObject>();
        foreach (var o in searcher.Get()) list.Add(o);
        return list;
    }

    public static List<ManagementBaseObject> Query(string wql, int timeoutSeconds = 30) => Query(Cimv2, wql, timeoutSeconds);

    public static object? P(this ManagementBaseObject o, string name)
    {
        try { return o[name]; } catch (ManagementException) { return null; }
    }

    public static string? S(this ManagementBaseObject o, string name) => o.P(name)?.ToString()?.Trim() is { Length: > 0 } s ? s : null;
    public static ulong? U(this ManagementBaseObject o, string name) => o.P(name) is { } v ? Convert.ToUInt64(v) : null;
    public static int? I(this ManagementBaseObject o, string name) => o.P(name) is { } v ? Convert.ToInt32(v) : null;
    public static bool? B(this ManagementBaseObject o, string name) => o.P(name) is bool b ? b : null;

    public static DateTime? D(this ManagementBaseObject o, string name)
    {
        var s = o.S(name);
        if (s is null) return null;
        try { return ManagementDateTimeConverter.ToDateTime(s); } catch { return null; }
    }
}
