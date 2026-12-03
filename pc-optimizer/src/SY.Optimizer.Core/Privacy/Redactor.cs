using System.Text.RegularExpressions;

namespace SY.Optimizer.Core.Privacy;

/// <summary>
/// Removes personal identifiers before anything leaves the machine (optional AI providers).
/// Known identifiers (user/computer names, SSIDs, serials) are replaced first, then generic patterns.
/// </summary>
public sealed class Redactor
{
    readonly List<(string Value, string Token)> _known = new();

    static readonly Regex Email = new(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}", RegexOptions.Compiled);
    static readonly Regex UserPath = new(@"(?i)([A-Z]:\\Users\\)[^\\/:*?""<>|\r\n]+", RegexOptions.Compiled);
    static readonly Regex Ipv4 = new(@"\b(?:(?:25[0-5]|2[0-4]\d|1?\d?\d)\.){3}(?:25[0-5]|2[0-4]\d|1?\d?\d)\b", RegexOptions.Compiled);
    static readonly Regex Ipv6 = new(@"(?i)\b(?:[0-9a-f]{1,4}:){2,7}[0-9a-f]{1,4}\b|(?i)\bfe80::[0-9a-f:%]+", RegexOptions.Compiled);
    static readonly Regex Mac = new(@"(?i)\b(?:[0-9a-f]{2}[:-]){5}[0-9a-f]{2}\b", RegexOptions.Compiled);
    static readonly Regex Phone = new(@"\b0\d{1,2}-?\d{3}-?\d{4}\b|\+\d{6,15}\b", RegexOptions.Compiled);
    static readonly Regex Guid = new(@"(?i)\b[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\b", RegexOptions.Compiled);
    static readonly Regex Sid = new(@"\bS-1-5-21-\d+-\d+-\d+-\d+\b", RegexOptions.Compiled);
    static readonly Regex DocumentFile = new(@"(?i)[^\\/:*?""<>|\r\n\s]+\.(docx?|xlsx?|pptx?|pdf|txt|jpe?g|png|heic|mp4|mov|zip|rar|7z|csv|pst|ost)\b", RegexOptions.Compiled);

    public Redactor AddKnown(string? value, string token)
    {
        if (!string.IsNullOrWhiteSpace(value) && value.Trim().Length >= 3)
            _known.Add((value.Trim(), token));
        return this;
    }

    public string Redact(string? text)
    {
        if (string.IsNullOrEmpty(text)) return text ?? "";
        // Generic e-mail first: replacing a known user name inside an address would break the e-mail pattern and leak the domain.
        var s = Email.Replace(text, "[EMAIL]");
        foreach (var (value, token) in _known.OrderByDescending(k => k.Value.Length))
            s = Regex.Replace(s, Regex.Escape(value), token, RegexOptions.IgnoreCase);
        s = UserPath.Replace(s, "$1[USER]");
        s = Sid.Replace(s, "[SID]");
        s = Guid.Replace(s, "[GUID]");
        s = Mac.Replace(s, "[MAC]");
        s = Ipv6.Replace(s, "[IPV6]");
        s = Ipv4.Replace(s, m => IsPublicDns(m.Value) ? m.Value : "[IP]");
        s = Phone.Replace(s, "[PHONE]");
        s = DocumentFile.Replace(s, "[FILE]");
        return s;
    }

    static bool IsPublicDns(string ip) => ip is "1.1.1.1" or "8.8.8.8" or "8.8.4.4" or "9.9.9.9" or "1.0.0.1";
}
