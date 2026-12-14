namespace CyPersonalWebsite.Api.Data;

// The rules for a push address (PushDevice), kept in one place like Data/Handles.cs
public static class PushDevices
{
    public const int EndpointMaxLength = 1000;
    public const int KeyMaxLength = 200;

    // How many phones one account can have notifications on. Adding one more drops the oldest.
    public const int MaxPerMember = 10;

    // The push services phones use. The API sends a request to whatever address a phone gives it, so
    // only these hosts are allowed: otherwise anyone could make the server call any address they like.
    // Apple (iPhone and iPad), Google (Chrome and most Android browsers), Mozilla (Firefox) and
    // Microsoft (Edge on Windows, which shares Google's on Android).
    private static readonly string[] Hosts =
    [
        "push.apple.com",
        "fcm.googleapis.com",
        "push.services.mozilla.com",
        "notify.windows.com",
    ];

    // True for an https address at one of the push services above (the host itself or a part of it,
    // such as web.push.apple.com)
    public static bool IsAllowedEndpoint(string? endpoint)
    {
        if (string.IsNullOrWhiteSpace(endpoint) || endpoint.Length > EndpointMaxLength)
        {
            return false;
        }
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort)
        {
            return false;
        }
        var host = uri.Host.ToLowerInvariant();
        return Hosts.Any(allowed => host == allowed || host.EndsWith("." + allowed, StringComparison.Ordinal));
    }

    // The phone's keys are URL-safe base64 (letters, digits, - and _), with no padding
    public static bool IsValidKey(string? key) =>
        !string.IsNullOrEmpty(key)
        && key.Length <= KeyMaxLength
        && key.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '=');
}
