using System.Text;
using CyPersonalWebsite.Api.Data;
using Microsoft.AspNetCore.WebUtilities;

namespace CyPersonalWebsite.Api.Services;

// The emails the API sends, each written in one place, like Laravel's Mailable classes.
public static class Emails
{
    // Sent after signing up, and again when the person asks for a new link
    public static Email ConfirmEmail(AppUser user, string link) => new(
        user.Email ?? "",
        "Confirm your email address",
        $"""
        Hi {NameOf(user)},

        Thanks for signing up to tancheeyang.com. Open this link to confirm your email address:

        {link}

        The link works for a day. After you confirm, I'll look at your sign-up and let you in.

        If you didn't sign up, ignore this email and the account will be deleted in a week.
        """);

    // Sent to the owner once a new account has confirmed its email and is waiting
    public static Email NewSignUp(string ownerEmail, AppUser user, string membersLink) => new(
        ownerEmail,
        $"New sign-up: {NameOf(user)}",
        $"""
        Someone confirmed their email and is waiting for you to let them in.

        Name: {user.DisplayName ?? "(none given)"}
        Email: {user.Email}
        How they know you: {user.HowYouKnowMe ?? "(none given)"}

        Approve or reject them here:
        {membersLink}
        """);

    // Sent when the owner approves an account
    public static Email Approved(AppUser user, string link) => new(
        user.Email ?? "",
        "You're in",
        $"""
        Hi {NameOf(user)},

        Your account on tancheeyang.com is approved. Sign in to start using the tracker:

        {link}
        """);

    // Sent when someone asks to reset a forgotten password
    public static Email PasswordReset(AppUser user, string link) => new(
        user.Email ?? "",
        "Reset your password",
        $"""
        Hi {NameOf(user)},

        Someone asked to reset the password for your account on tancheeyang.com. Open this link to choose
        a new one:

        {link}

        The link works for an hour, and only once. If you didn't ask, ignore this email: your password
        stays as it is.
        """);

    // Sent after the password was reset, so a reset nobody asked for doesn't go unnoticed
    public static Email PasswordChanged(AppUser user, string link) => new(
        user.Email ?? "",
        "Your password was changed",
        $"""
        Hi {NameOf(user)},

        The password for your account on tancheeyang.com was just changed. Anywhere else you were signed
        in will be signed out within a few minutes.

        If that wasn't you, reset it again straight away from the sign-in page:

        {link}
        """);

    private static string NameOf(AppUser user) =>
        string.IsNullOrWhiteSpace(user.DisplayName) ? "there" : user.DisplayName;
}

// Links back to the website, built from the Site:Url setting, like Laravel's url() helper with APP_URL
public static class SiteLinks
{
    public static string To(IConfiguration config, string pathAndQuery)
    {
        var siteUrl = config["Site:Url"];
        if (string.IsNullOrWhiteSpace(siteUrl))
        {
            throw new InvalidOperationException("Site:Url isn't set, so emails can't link back to the website.");
        }
        return siteUrl.TrimEnd('/') + pathAndQuery;
    }
}

// Identity's tokens have characters like + and / that links mangle, so links carry them in a link-safe
// form (base64url), and the endpoints turn them back
public static class LinkTokens
{
    public static string Encode(string token) => WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));

    // The token, or null when what came back isn't a link-safe token at all
    public static string? Decode(string? linkToken)
    {
        if (string.IsNullOrEmpty(linkToken))
        {
            return null;
        }
        try
        {
            return Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(linkToken));
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
