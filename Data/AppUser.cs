using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;

namespace CyPersonalWebsite.Api.Data;

// A user account. IdentityUser already has Email, PasswordHash, EmailConfirmed, the lockout
// fields and more, a bit like Laravel's User model. We only add what's missing.
//
// Getting in takes two steps (see Data/MemberApproval.cs): confirm your email address, then wait
// for the owner to approve you. Until both are done, the account can't see anything members see.
public class AppUser : IdentityUser
{
    // The name the site shows, such as "Chee Yang"
    public string? DisplayName { get; set; }

    // Your page's address, such as "aina" for tancheeyang.com/u/aina. Null until you choose one, and
    // without one you have no page. Always lower case and unique (see Data/Handles.cs).
    [MaxLength(Handles.MaxLength)]
    public string? Handle { get; set; }

    // Your picture: a key such as "kettlebell-sky" for one of the site's icons on a colour, or null for
    // your initials on green, as before avatars (see Data/Avatars.cs). Public, like the display name.
    [MaxLength(Avatars.MaxLength)]
    public string? Avatar { get; set; }

    // What the person wrote in "How do you know me?" when signing up, for the owner to read before
    // approving. Empty for accounts made before sign-up asked.
    [MaxLength(MemberApproval.HowYouKnowMeMaxLength)]
    public string? HowYouKnowMe { get; set; }

    // When the owner let this account in; null while it's waiting. Accounts made before approval
    // existed were all marked approved by the migration that added this.
    public DateTime? ApprovedAt { get; set; }

    // When the account was made, in UTC. Accounts that never confirm their email are deleted a week
    // later (see Services/UnconfirmedAccountCleanup.cs).
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // When the last confirmation email went out, so asking again and again can't flood someone's inbox
    public DateTime? ConfirmationSentAt { get; set; }

    // The site's language for this member, "en" or "zh" (Data/Languages.cs): their emails come in it,
    // and the site switches to it when they sign in. Accounts made before it existed are "en".
    [MaxLength(Languages.MaxLength)]
    public string Language { get; set; } = Languages.English;

    // The accent colour this member picked for the tracker, one of Data/AccentColours.cs. Saved on the
    // account so it follows them to every device. A new account starts with "peach".
    [MaxLength(AccentColours.MaxLength)]
    public string AccentColour { get; set; } = AccentColours.Default;

    // Notifications this member turned off, for every phone where the app has notifications on
    // (Data/PushDevice.cs). Stored as "off" so that false, the value a new column gets, means on: a
    // member who turns notifications on for a phone gets all of them unless they switch one off. They're
    // shown to the site the other way round, as kudos, notes and newSignUps (Endpoints/PushEndpoints.cs).
    public bool KudosPushOff { get; set; }

    // A note someone left on one of their sessions (Data/SessionNote.cs)
    public bool NotePushOff { get; set; }

    // Only the site's owner hears about new sign-ups
    public bool SignUpPushOff { get; set; }
}
