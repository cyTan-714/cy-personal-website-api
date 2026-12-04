namespace CyPersonalWebsite.Api.Endpoints;

// The site counts days in Malaysian time: "today" starts at midnight in Kuala Lumpur, and a week
// runs from Monday to Sunday. The database stores times in UTC, so these turn a UTC time into its
// Malaysian day, and a Malaysian day back into UTC. Like Carbon's ->setTimezone('Asia/Kuala_Lumpur'),
// ->startOfDay() and ->startOfWeek().
public static class MalaysiaTime
{
    public static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kuala_Lumpur");

    // Today's date in Malaysia
    public static DateOnly Today() => DateOf(DateTime.UtcNow);

    // The Malaysian day a UTC time falls on
    public static DateOnly DateOf(DateTime utc) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, Zone));

    // Midnight at the start of a Malaysian day, in UTC
    public static DateTime StartOf(DateOnly day) =>
        TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue), Zone);

    // The Monday of the week a day is in. DayOfWeek counts from Sunday (0), so this turns it
    // into days since Monday: Monday 0, Tuesday 1 ... Sunday 6.
    public static DateOnly WeekOf(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
}
