using WebPush;

namespace CyPersonalWebsite.Api.Services;

// The "Push" settings, like a config/services.php entry in Laravel. The key pair (VAPID) proves to
// Apple and Google that our notifications come from us. It's made once, with
// `dotnet run -- generate-vapid-keys`, and kept in Render as Push__VapidPublicKey and
// Push__VapidPrivateKey (on your computer: dotnet user-secrets). The private key never goes in the repo.
// Subject tells the push services who to contact about our messages: the site's address, never an email.
public class PushOptions
{
    public const string Section = "Push";

    public string VapidPublicKey { get; set; } = "";
    public string VapidPrivateKey { get; set; } = "";
    public string Subject { get; set; } = "";

    // Without both keys nothing is sent, and the site keeps its notifications switch hidden
    public bool IsSetUp => !string.IsNullOrWhiteSpace(VapidPublicKey) && !string.IsNullOrWhiteSpace(VapidPrivateKey);

    public VapidDetails ToVapidDetails() => new(Subject, VapidPublicKey.Trim(), VapidPrivateKey.Trim());

    // Stops the API at start-up with a clear message when the keys are there but can't work, instead of
    // every notification failing later
    public void Validate()
    {
        if (!IsSetUp)
        {
            return;
        }
        try
        {
            VapidHelper.ValidateSubject(Subject);
            VapidHelper.ValidatePublicKey(VapidPublicKey.Trim());
            VapidHelper.ValidatePrivateKey(VapidPrivateKey.Trim());
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException)
        {
            // A key that isn't plain URL-safe base64 (FormatException) usually has something pasted with
            // it, such as "Push__VapidPublicKey=" or quotes
            throw new InvalidOperationException(
                "The Push settings can't be used: " + exception.Message +
                " Each key setting must hold only the key itself, with no name, = or quotes in front." +
                " Check them with `dotnet user-secrets list` (on Render: Environment), or make a new pair with" +
                " `dotnet run -- generate-vapid-keys`. Push:Subject must be the site's address.");
        }
    }
}
