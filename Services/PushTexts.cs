using CyPersonalWebsite.Api.Data;

namespace CyPersonalWebsite.Api.Services;

// What a notification says, and where tapping it goes. Url is a path on the site; Tag names the
// notification on the phone, so a newer one with the same tag replaces the older one instead of piling
// up (the kudos on one session show as one). The site's service worker shows it (Part 82).
public record PushMessage(string Title, string Body, string Url, string Tag);

// The notifications' words, in the member's language (AppUser.Language), like Emails.cs. Only display
// names ever appear, never an email: the text passes through Apple's or Google's servers (encrypted,
// but still), and shows on a lock screen anyone nearby can read.
public static class PushTexts
{
    // Kudos on your session. With others in the last few hours: "Mei and 2 others gave kudos".
    public static PushMessage Kudos(AppUser to, int sessionId, string sessionTitle, string? giverName, int othersRecently)
    {
        var chinese = to.Language == Languages.Chinese;
        var title = string.IsNullOrWhiteSpace(sessionTitle) ? null : sessionTitle.Trim();
        var name = string.IsNullOrWhiteSpace(giverName) ? null : giverName.Trim();
        string heading, body;
        if (chinese)
        {
            heading = title is null ? "你的训练收到了点赞" : $"「{title}」收到了点赞";
            name ??= "一位成员";
            body = othersRecently > 0 ? $"{name}等{othersRecently + 1}人点了赞" : $"{name}点了赞";
        }
        else
        {
            heading = title is null ? "Kudos on your session" : $"Kudos on {title}";
            name ??= "A member";
            body = othersRecently switch
            {
                0 => $"{name} gave kudos",
                1 => $"{name} and 1 other gave kudos",
                _ => $"{name} and {othersRecently} others gave kudos",
            };
        }
        return new PushMessage(heading, body, $"/dashboard/sessions/{sessionId}", $"kudos-{sessionId}");
    }

    // A note on your session: who left it, not what it says, as anyone near the phone can read this
    public static PushMessage Note(AppUser to, int sessionId, string sessionTitle, string? writerName)
    {
        var title = string.IsNullOrWhiteSpace(sessionTitle) ? null : sessionTitle.Trim();
        var name = string.IsNullOrWhiteSpace(writerName) ? null : writerName.Trim();
        var (heading, body) = to.Language == Languages.Chinese
            ? (title is null ? "你的训练收到了留言" : $"「{title}」收到了留言", $"{name ?? "一位成员"}给你留了言")
            : (title is null ? "A note on your session" : $"A note on {title}", $"{name ?? "A member"} left you a note");
        return new PushMessage(heading, body, $"/dashboard/sessions/{sessionId}", $"notes-{sessionId}");
    }

    // For the owner: someone confirmed their email and waits to be let in. No name: the Members page has it.
    public static PushMessage NewSignUp(AppUser to) => to.Language == Languages.Chinese
        ? new("有新注册待审核", "有人在等你批准。", "/dashboard/members", "new-sign-up")
        : new("New sign-up waiting", "Someone is waiting for you to approve them.", "/dashboard/members", "new-sign-up");

    // "Send a test" in Settings
    public static PushMessage Test(AppUser to) => to.Language == Languages.Chinese
        ? new("通知已开启", "以后的通知会像这样显示在这台手机上。", "/dashboard/settings", "test")
        : new("Notifications are on", "This is how they'll look on this phone.", "/dashboard/settings", "test");
}
