using SY.Optimizer.Core.Models;

namespace SY.Optimizer.Data;

public enum AiProviderKind { None, Claude, OpenAI, Ollama }
public enum ThemeKind { Dark, Light }

public sealed class AppSettings
{
    public Lang Language { get; set; } = Lang.He;
    public ThemeKind Theme { get; set; } = ThemeKind.Dark;
    public ScanMode DefaultMode { get; set; } = ScanMode.Quick;
    public bool CreateRestorePointBeforeFixes { get; set; } = true;
    public string? TechnicianName { get; set; }
    public string? CustomerName { get; set; }
    public string? CustomerPhone { get; set; }
    public string? TicketNumber { get; set; }
    public AiProviderKind AiProvider { get; set; } = AiProviderKind.None;
    public string? AiModel { get; set; }
    public string? AiEndpoint { get; set; }
    /// <summary>Encrypted with the platform secret protector (DPAPI on Windows). Never stored in plain text.</summary>
    public string? AiApiKeyProtected { get; set; }
    /// <summary>User explicitly agreed to send a redacted summary to the chosen AI provider.</summary>
    public bool AiConsent { get; set; }
    public bool AiPreviewBeforeSend { get; set; } = true;
    public int SampleSeconds { get; set; } = 8;
    public string? LargeScanRoot { get; set; }
    public bool IncludeDuplicateScanInDeep { get; set; } = true;
}

public interface ISecretProtector
{
    string Protect(string plain);
    string? Unprotect(string protectedValue);
}

public sealed class SettingsStore
{
    readonly Database _db;
    public SettingsStore(Database db) => _db = db;

    public AppSettings Load()
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT value FROM settings WHERE key='app'";
        return cmd.ExecuteScalar() is string json ? (Json.Deserialize<AppSettings>(json) ?? new()) : new();
    }

    public void Save(AppSettings s)
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO settings(key,value) VALUES('app',$v) ON CONFLICT(key) DO UPDATE SET value=excluded.value";
        cmd.Parameters.AddWithValue("$v", Json.Serialize(s));
        cmd.ExecuteNonQuery();
    }
}
