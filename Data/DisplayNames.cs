namespace CyPersonalWebsite.Api.Data;

// The name other people see on your public sessions, your reviews and your share cards. It's the one
// thing about an account that other people ever see, so it must never carry an email address (see
// "Member privacy" in CLAUDE.md). Like a Laravel rule: nullable|max:40|not_regex:/@/
public static class DisplayNames
{
    public const int MaxLength = 40;

    // The name to save (trimmed, or null when it's blank) or the message to show under the field
    public static (string? Name, string? Error) Clean(string? input)
    {
        var name = input?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            return (null, null);
        }
        if (name.Length > MaxLength)
        {
            return (null, $"Keep your name to {MaxLength} characters or fewer.");
        }
        // '\uFF20' is the full-width @ that some phone keyboards type
        if (name.Contains('@') || name.Contains('\uFF20'))
        {
            return (null, "Leave out the @: other people see your name, so it can't be an email address.");
        }
        if (name.Any(char.IsControl))
        {
            return (null, "Use letters, numbers, spaces and punctuation only.");
        }
        return (name, null);
    }
}
