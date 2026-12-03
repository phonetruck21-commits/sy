using System.Globalization;

namespace SY.Optimizer.Core.Diagnostics;

public static class Fmt
{
    public static string Bytes(ulong b)
    {
        string[] u = { "B", "KB", "MB", "GB", "TB" };
        double v = b; int i = 0;
        while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
        return v.ToString(i == 0 ? "0" : v < 10 ? "0.0" : "0", CultureInfo.InvariantCulture) + " " + u[i];
    }
    public static string Bytes(long b) => Bytes((ulong)Math.Max(0, b));
    public static string Pct(double p) => p.ToString("0.#", CultureInfo.InvariantCulture) + "%";
    public static string Num(double n) => n.ToString("0.#", CultureInfo.InvariantCulture);
    public static string Date(DateTime d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
    public static string DateTimeShort(DateTimeOffset d) => d.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
    public static string Duration(TimeSpan t) => t.TotalHours >= 24 ? $"{(int)t.TotalDays}d {t.Hours}h" : t.TotalMinutes >= 60 ? $"{(int)t.TotalHours}h {t.Minutes}m" : t.TotalSeconds >= 60 ? $"{(int)t.TotalMinutes}m {t.Seconds}s" : $"{t.TotalSeconds:0.#}s";
}
