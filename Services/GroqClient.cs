using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CyPersonalWebsite.Api.Services;

// Groq's settings, from the "Groq" section of the config, like config/services.php in Laravel.
// ApiKey is a secret: it lives in Render's environment (Groq__ApiKey) or in .NET user secrets on your
// computer, never in appsettings.json. Without one, LogLlm answers instead and nothing is ever sent.
public class GroqOptions
{
    public const string Section = "Groq";

    public string ApiKey { get; set; } = "";

    // Which model answers. A config value, so trying another model needs no code change.
    public string Model { get; set; } = "openai/gpt-oss-120b";

    // How hard a reasoning model thinks before it answers: low, medium or high. Low is plenty for a short
    // note and keeps it quick. Leave it empty for a model that doesn't reason, which would turn it away.
    public string ReasoningEffort { get; set; } = "low";
}

// Asks Groq's free plan for a short text. Groq's API takes the same requests as OpenAI's chat API, so
// it's one HTTPS request with HttpClient, the same way ResendMailer sends emails, and no package is
// needed. The HttpClient comes from AddHttpClient in Program.cs with the address, key and timeout set.
public class GroqClient(HttpClient http, GroqOptions options, ILogger<GroqClient> logger) : ILlmClient
{
    public static void Configure(HttpClient http, GroqOptions options)
    {
        // The trailing slash matters: "chat/completions" is added on to the end of it
        http.BaseAddress = new Uri("https://api.groq.com/openai/v1/");
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiKey);
        http.DefaultRequestHeaders.UserAgent.ParseAdd("CyPersonalWebsite.Api/1.0");
        // A reasoning model thinks before it writes, so allow longer than an email. The page that asks
        // doesn't wait for this: the site loads the note on its own, after the rest of Home.
        http.Timeout = TimeSpan.FromSeconds(20);
    }

    public string Model => options.Model;

    public async Task<string?> CompleteAsync(LlmPrompt prompt, CancellationToken cancellationToken = default)
    {
        // A dictionary rather than an anonymous object, so the reasoning settings can be left out for
        // models that don't take them
        var body = new Dictionary<string, object>
        {
            ["model"] = options.Model,
            ["messages"] = new object[]
            {
                new { role = "system", content = prompt.Instructions },
                new { role = "user", content = prompt.Input },
            },
            // The thinking counts towards this too, so it's well above the answer's own length
            ["max_completion_tokens"] = prompt.MaxTokens,
            ["temperature"] = 0.6,
        };
        if (!string.IsNullOrWhiteSpace(options.ReasoningEffort))
        {
            body["reasoning_effort"] = options.ReasoningEffort;
            // Only the answer comes back, not the model's thinking: less to download and nothing to strip
            body["include_reasoning"] = false;
        }

        try
        {
            // Sent as a finished string, so the request says its length up front. PostAsJsonAsync would
            // stream it in chunks with no length, which some servers turn away.
            using var content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
            using var response = await http.PostAsync("chat/completions", content, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                // Groq explains what went wrong, such as a wrong key, an unknown model or the daily limit
                // (429). Only the start is logged; the input (member data) never is.
                var reason = await response.Content.ReadAsStringAsync(cancellationToken);
                logger.LogError("Groq didn't answer: {Status} {Reason}", (int)response.StatusCode, reason.Length > 300 ? reason[..300] : reason);
                return null;
            }

            var reply = await response.Content.ReadFromJsonAsync<ChatReply>(cancellationToken);
            var choice = reply?.Choices?.FirstOrDefault();
            var text = choice?.Message?.Content?.Trim();
            if (string.IsNullOrEmpty(text))
            {
                // Usually "length": the thinking used up max_completion_tokens before any answer was written
                logger.LogWarning("Groq answered with no text (finish reason {Reason})", choice?.FinishReason ?? "unknown");
                return null;
            }
            return text;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or JsonException)
        {
            logger.LogError(exception, "Couldn't get an answer from Groq");
            return null;
        }
    }

    // Only the parts of Groq's answer we read. JSON names are matched without caring about case, but
    // finish_reason has an underscore, so it's named here.
    private sealed record ChatReply(List<ChatChoice>? Choices);

    private sealed record ChatChoice(ChatMessage? Message, [property: JsonPropertyName("finish_reason")] string? FinishReason);

    private sealed record ChatMessage(string? Content);
}
