using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Anthropic;
using Anthropic.Models.Beta.Messages;
using SY.Optimizer.Core.Models;

namespace SY.Optimizer.Ai;

public sealed record AiAdvice(string Text, IReadOnlyList<string> ReferencedFindingIds, string Provider, string Model);

public interface IAiProvider
{
    string Name { get; }
    Task<string> CompleteAsync(string system, string user, CancellationToken ct);
}

/// <summary>Claude via the official Anthropic C# SDK.</summary>
public sealed class ClaudeProvider : IAiProvider
{
    public const string DefaultModel = "claude-opus-5-5";
    readonly AnthropicClient _client;
    readonly string _model;

    public ClaudeProvider(string apiKey, string? model = null)
    {
        _client = new AnthropicClient { ApiKey = apiKey };
        _model = string.IsNullOrWhiteSpace(model) ? DefaultModel : model;
    }

    public string Name => "Claude";

    public async Task<string> CompleteAsync(string system, string user, CancellationToken ct)
    {
        var response = await _client.Beta.Messages.Create(new MessageCreateParams
        {
            Model = _model,
            MaxTokens = 16000,
            System = system,
            OutputConfig = new BetaOutputConfig { Effort = Effort.Medium },
            // Server-side refusal fallback: if the model declines, the API re-serves the request on a fallback model in the same call.
            Betas = ["server-side-fallback-2026-07-01"],
            Fallbacks = new Default(),
            Messages = [new BetaUserMessageParam { Content = user }],
        }, cancellationToken: ct);

        if (response.StopReason == "refusal")
            return "The AI provider declined to answer this request. The local diagnosis above remains valid.";
        var text = string.Concat(response.Content.Select(b => b.Value).OfType<BetaTextBlock>().Select(t => t.Text));
        if (response.StopReason == "max_tokens") text += "\n\n[…]";
        return text;
    }
}

/// <summary>OpenAI Chat Completions (or a compatible endpoint).</summary>
public sealed class OpenAiProvider : IAiProvider
{
    readonly HttpClient _http;
    readonly string _model;
    readonly Uri _endpoint;

    public OpenAiProvider(HttpClient http, string apiKey, string model, string? endpoint = null)
    {
        _http = http; _model = model;
        _endpoint = new Uri(string.IsNullOrWhiteSpace(endpoint) ? "https://api.openai.com/v1/chat/completions" : endpoint);
        _http.DefaultRequestHeaders.Authorization = new("Bearer", apiKey);
    }

    public string Name => "OpenAI";

    public async Task<string> CompleteAsync(string system, string user, CancellationToken ct)
    {
        var body = new { model = _model, messages = new object[] { new { role = "system", content = system }, new { role = "user", content = user } } };
        using var resp = await _http.PostAsJsonAsync(_endpoint, body, ct);
        var json = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode) throw new HttpRequestException($"OpenAI error {(int)resp.StatusCode}: {Trim(json)}");
        return JsonNode.Parse(json)?["choices"]?[0]?["message"]?["content"]?.GetValue<string>() ?? "";
    }

    static string Trim(string s) => s.Length > 300 ? s[..300] : s;
}

/// <summary>Local model through Ollama (no data leaves the machine/LAN).</summary>
public sealed class OllamaProvider : IAiProvider
{
    readonly HttpClient _http;
    readonly string _model;
    readonly Uri _endpoint;

    public OllamaProvider(HttpClient http, string model, string? endpoint = null)
    {
        _http = http; _model = model;
        _endpoint = new Uri(string.IsNullOrWhiteSpace(endpoint) ? "http://localhost:11434/api/chat" : endpoint);
    }

    public string Name => "Ollama";

    public async Task<string> CompleteAsync(string system, string user, CancellationToken ct)
    {
        var body = new { model = _model, stream = false, messages = new object[] { new { role = "system", content = system }, new { role = "user", content = user } } };
        using var resp = await _http.PostAsJsonAsync(_endpoint, body, ct);
        var json = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode) throw new HttpRequestException($"Ollama error {(int)resp.StatusCode}");
        return JsonNode.Parse(json)?["message"]?["content"]?.GetValue<string>() ?? "";
    }
}

public sealed class AiAdvisor
{
    readonly IAiProvider _provider;
    readonly string _model;
    public AiAdvisor(IAiProvider provider, string model) { _provider = provider; _model = model; }

    /// <summary>Sends the already-previewed, redacted context. Caller must have verified user consent.</summary>
    public async Task<AiAdvice> AdviseAsync(string redactedContext, Lang lang, IEnumerable<string> knownFindingIds, bool consentGiven, CancellationToken ct)
    {
        if (!consentGiven) throw new InvalidOperationException("AI consent was not given. Nothing was sent.");
        var text = await _provider.CompleteAsync(AiContextBuilder.SystemPrompt(lang), AiContextBuilder.Wrap(redactedContext), ct);
        // The AI response is displayed as text only. Referenced finding ids are mapped to existing, allow-listed fixes; nothing else is executable.
        var ids = knownFindingIds.Where(id => text.Contains(id, StringComparison.Ordinal)).Distinct().ToList();
        return new AiAdvice(Sanitize(text), ids, _provider.Name, _model);
    }

    /// <summary>Strips any code blocks so the UI never presents copy-paste commands from the model.</summary>
    public static string Sanitize(string text) => Regex.Replace(text, "```[\\s\\S]*?```", "[code removed]");
}
