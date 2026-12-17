namespace CyPersonalWebsite.Api.Services;

// One question for an AI model: fixed instructions (the "system" message), the input it works on, and
// how long the answer may be. DevSample is what LogLlm answers on your computer when no AI key is set,
// so a feature can be tried without one; the caller writes it in the shape it expects back.
public record LlmPrompt(string Instructions, string Input, int MaxTokens = 1500, string? DevSample = null);

// Asks an AI model for a short text, like the IMailer for emails: endpoints ask for an ILlmClient and
// don't care which company answers, so the provider can change in one class. In Laravel you'd bind an
// interface to a class in a service provider and type-hint the interface in your controller.
//
// CompleteAsync never throws: it answers null and logs the problem. An AI service that is slow, down
// or over its free limit must never break the page that asked; the caller shows nothing instead.
public interface ILlmClient
{
    // The model's name, saved next to what it wrote, so an old note says which model made it
    string Model { get; }

    Task<string?> CompleteAsync(LlmPrompt prompt, CancellationToken cancellationToken = default);
}

// Stands in when no AI key is set, like LogMailer for emails. On your computer it answers the prompt's
// DevSample, so the feature works without a key. On Render it answers null (no AI feature), so a missing
// key can never cost anything or show made-up text to members. The input isn't logged: it's member data.
public class LogLlm(ILogger<LogLlm> logger, IHostEnvironment environment) : ILlmClient
{
    public string Model => "none";

    public Task<string?> CompleteAsync(LlmPrompt prompt, CancellationToken cancellationToken = default)
    {
        if (environment.IsDevelopment())
        {
            logger.LogInformation("No AI key is set, so this answer is the sample, not a real one");
            return Task.FromResult(prompt.DevSample);
        }
        logger.LogWarning("No AI key is set (Groq__ApiKey), so nothing was asked");
        return Task.FromResult<string?>(null);
    }
}
