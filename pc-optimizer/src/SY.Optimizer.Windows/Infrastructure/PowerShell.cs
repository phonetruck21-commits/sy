using System.Text;
using System.Text.Json;

namespace SY.Optimizer.Windows.Infrastructure;

/// <summary>
/// Runs PowerShell scripts that are fixed templates inside this assembly. Dynamic values are inserted only through
/// <see cref="Quote"/> (single-quoted literal, all quote characters escaped) after allow-list validation.
/// Scripts are passed with -EncodedCommand so no command-line parsing is involved.
/// </summary>
public static class PowerShell
{
    static readonly string Exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe");

    const string Prelude = "$ErrorActionPreference='Stop';$ProgressPreference='SilentlyContinue';$WarningPreference='SilentlyContinue';[Console]::OutputEncoding=[Text.Encoding]::UTF8;";

    /// <summary>PowerShell single-quoted literal. PowerShell treats ‘ ’ ‚ ‛ as single quotes too, so they are doubled as well.</summary>
    public static string Quote(string value)
    {
        var sb = new StringBuilder("'");
        foreach (var c in value)
        {
            if (c is '\'' or '\u2018' or '\u2019' or '\u201A' or '\u201B') sb.Append(c);
            if (c is '\r' or '\n' or '\0') continue;
            sb.Append(c);
        }
        return sb.Append('\'').ToString();
    }

    public static async Task<ProcessResult> RunAsync(string script, TimeSpan timeout, CancellationToken ct)
    {
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(Prelude + script));
        return await ProcessRunner.RunAsync(Exe, new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-EncodedCommand", encoded }, timeout, ct, Encoding.UTF8);
    }

    /// <summary>Runs a script whose last statement pipes to ConvertTo-Json; returns the parsed JSON (array-normalised) or null.</summary>
    public static async Task<JsonElement?> JsonAsync(string script, TimeSpan timeout, CancellationToken ct)
    {
        var r = await RunAsync(script, timeout, ct);
        if (r.ExitCode != 0 || string.IsNullOrWhiteSpace(r.StdOut)) return null;
        try
        {
            using var doc = JsonDocument.Parse(r.StdOut);
            var root = doc.RootElement.Clone();
            return root;
        }
        catch (JsonException) { return null; }
    }

    public static IEnumerable<JsonElement> Items(JsonElement? e)
    {
        if (e is not { } el) yield break;
        if (el.ValueKind == JsonValueKind.Array) foreach (var x in el.EnumerateArray()) yield return x;
        else if (el.ValueKind == JsonValueKind.Object) yield return el;
    }

    public static string? Str(this JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind is not JsonValueKind.Null and not JsonValueKind.Undefined ? (v.ValueKind == JsonValueKind.String ? v.GetString() : v.ToString()) : null;
    public static long? Long(this JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var l) ? l : null;
    public static bool? Bool(this JsonElement e, string name) => e.TryGetProperty(name, out var v) ? v.ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => null } : null;
}
