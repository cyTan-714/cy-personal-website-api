using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace CyPersonalWebsite.Api.Services;

// Resend's settings, from the "Resend" section of the config, like config/services.php in Laravel.
// ApiKey is a secret: it lives in Render's environment (Resend__ApiKey) or in .NET user secrets on
// your computer, never in appsettings.json. Without one, emails go to the log (LogMailer) instead.
public class ResendOptions
{
    public const string Section = "Resend";

    public string ApiKey { get; set; } = "";

    // The sender people see. The address doesn't need an inbox, but its domain must be verified in Resend.
    public string From { get; set; } = "";
}

// Sends emails through Resend's HTTP API, like Laravel's 'resend' mail driver. Render's free plan
// blocks the SMTP ports, so it's one HTTPS request per email, and no package is needed for that.
// The HttpClient comes from AddHttpClient in Program.cs, with the address, key and timeout already
// set, like a configured Http::withToken() macro.
public class ResendMailer(HttpClient http, ResendOptions options, ILogger<ResendMailer> logger) : IMailer
{
    public static void Configure(HttpClient http, ResendOptions options)
    {
        http.BaseAddress = new Uri("https://api.resend.com/");
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiKey);
        // Resend turns away requests that don't say what's calling, and HttpClient doesn't by default
        http.DefaultRequestHeaders.UserAgent.ParseAdd("CyPersonalWebsite.Api/1.0");
        // A slow answer mustn't hold up sign-up or sign-in for long: the person can ask for the email again
        http.Timeout = TimeSpan.FromSeconds(10);
    }

    public async Task<bool> SendAsync(Email email, CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await http.PostAsJsonAsync("emails", new
            {
                from = options.From,
                to = new[] { email.To },
                subject = email.Subject,
                text = email.Text,
            }, cancellationToken);

            if (response.IsSuccessStatusCode)
            {
                return true;
            }

            // Resend explains what went wrong in the body, such as an unverified domain or the daily limit.
            // The address isn't logged: Render's log isn't the place for people's emails.
            var reason = await response.Content.ReadAsStringAsync(cancellationToken);
            logger.LogError("Resend didn't send \"{Subject}\": {Status} {Reason}", email.Subject, (int)response.StatusCode, reason);
            return false;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            logger.LogError(exception, "Couldn't reach Resend to send \"{Subject}\"", email.Subject);
            return false;
        }
    }
}
