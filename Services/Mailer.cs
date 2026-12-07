namespace CyPersonalWebsite.Api.Services;

// One email, plain text for now
public record Email(string To, string Subject, string Text);

// Sends emails, like Laravel's Mail facade. Endpoints ask for an IMailer and don't care how it sends,
// so the provider can change without touching them, the way MAIL_MAILER=log or resend does in Laravel.
//
// SendAsync never throws: it answers false and logs the problem. A failed email mustn't undo what
// the request already did, like creating the account; the person can ask for it again.
public interface IMailer
{
    Task<bool> SendAsync(Email email, CancellationToken cancellationToken = default);
}

// Writes emails to the log instead of sending them, like Laravel's 'log' mail driver. On your computer
// the whole email, link included, shows in the console, so you can click through without a provider.
// On Render, only the subject is logged: links in emails are as good as passwords, and the log isn't
// the place for them or for people's email addresses.
public class LogMailer(ILogger<LogMailer> logger, IHostEnvironment environment) : IMailer
{
    public Task<bool> SendAsync(Email email, CancellationToken cancellationToken = default)
    {
        if (environment.IsDevelopment())
        {
            logger.LogInformation("Email to {To}\nSubject: {Subject}\n\n{Text}", email.To, email.Subject, email.Text);
        }
        else
        {
            logger.LogWarning("No email provider is set up yet, so this email wasn't sent: {Subject}", email.Subject);
        }
        return Task.FromResult(true);
    }
}
