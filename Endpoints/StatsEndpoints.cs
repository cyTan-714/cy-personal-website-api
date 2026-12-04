using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using CyPersonalWebsite.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Endpoints;

// What the site sends for each event. Landing is true for the first page view of a visit.
public record EventRequest(string Name, string Path, string? Referrer, bool Landing);

// What GET /api/stats sends back, ready for the charts on the site's stats page. RecentVisits is
// the latest visits in those days, newest first.
public record StatsResponse(
    int Days,
    DateOnly From,
    DateOnly To,
    int Visits,
    int PageViews,
    List<DayCount> Daily,
    List<PageCount> TopPages,
    List<SiteCount> Referrers,
    List<EventCount> Clicks,
    List<RecentVisit> RecentVisits);

public record DayCount(DateOnly Date, int Visits, int PageViews);
public record PageCount(string Path, int Views);
public record SiteCount(string Site, int Visits);
public record EventCount(string Name, int Count);

// One visit: when it started, its first page, the website it came from and the visitor's shortened
// IP address (see VisitorIp.cs), which is null once the visit is over 60 days old
public record RecentVisit(DateTime At, string Path, string? Referrer, string? ShortenedIp);

// Visitor stats. The site reports page views and a few clicks to POST /api/events,
// and only the site's owner (you) can read them, from GET /api/stats.
// "partial" lets .NET write the code for the [GeneratedRegex] patterns at the bottom.
public static partial class StatsEndpoints
{
    // The only events the API accepts, so the table can't fill up with junk.
    // Like Rule::in([...]) in Laravel validation. The site sends these from src/lib/track.ts.
    private static readonly HashSet<string> KnownEvents =
    [
        "page_view",
        "resume_download",
        "email_click",
        "email_copy",
        "github_click",
        "linkedin_click",
        "api_ping",
    ];

    // Words in the user agent of search engines, link previews and testing tools.
    // They aren't people, so their visits don't count.
    private static readonly string[] BotWords =
        ["bot", "crawl", "spider", "slurp", "headless", "lighthouse", "preview", "facebookexternalhit"];

    // How many of the latest visits the stats page lists
    private const int RecentVisitCount = 20;

    public static IEndpointRouteBuilder MapStatsEndpoints(this IEndpointRouteBuilder app)
    {
        // Record one event. The site sends it with navigator.sendBeacon, which posts the
        // JSON as plain text. Plain text needs no CORS "preflight" (an extra request the
        // browser sends first to ask permission), but it means this endpoint reads the
        // JSON itself, instead of taking an EventRequest parameter like the auth endpoints do.
        app.MapPost("/api/events", async (HttpRequest request, ClaimsPrincipal user, AppDbContext db) =>
        {
            // A real event is a few dozen bytes. Turn away anything big before reading it.
            if (request.ContentLength > 1_000)
            {
                return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
            }

            EventRequest? input;
            try
            {
                input = await JsonSerializer.DeserializeAsync<EventRequest>(request.Body, JsonSerializerOptions.Web);
            }
            catch (JsonException)
            {
                return Results.BadRequest();
            }

            if (input is null || !KnownEvents.Contains(input.Name))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["name"] = ["Unknown event."],
                });
            }

            var path = NormalizePath(input.Path);
            if (path is null)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["path"] = ["Expected a page path, like /projects/this-website."],
                });
            }

            // Bots and your own visits (the login cookie came along, with the Owner role) aren't
            // counted. They still get the usual answer, so nothing looks different from outside.
            // Everyone else's visits count, signed in or not.
            var userAgent = request.Headers.UserAgent.ToString().ToLowerInvariant();
            var isBot = userAgent.Length == 0 || BotWords.Any(word => userAgent.Contains(word));
            if (isBot || user.IsInRole(SiteOwner.Role))
            {
                return Results.NoContent();
            }

            var landing = input.Name == "page_view" && input.Landing;
            db.VisitEvents.Add(new VisitEvent
            {
                Name = input.Name,
                Path = path,
                // Where a visit came from is only known on its first page
                Referrer = landing ? NormalizeSite(input.Referrer) : null,
                Landing = landing,
                // Shortened before it's saved: the full address is never stored (see VisitorIp.cs)
                ShortenedIp = VisitorIp.Shorten(VisitorIp.Of(request.HttpContext)),
                CreatedAt = DateTime.UtcNow,
            });
            await db.SaveChangesAsync();

            return Results.NoContent();
        }).RequireRateLimiting("events");

        // The totals for the stats page, for the last `days` days (30 if not given). Only the
        // site's owner may read them: signed out the answer is 401, and signed in as anyone else
        // it's 403 (the "Owner" policy, see Program.cs and Data/SiteOwner.cs).
        app.MapGet("/api/stats", async (AppDbContext db, int? days) =>
        {
            var dayCount = Math.Clamp(days ?? 30, 1, 365);

            // Today and the first day in Malaysian time, then midnight at the start of
            // the first day in UTC, which is how the database stores times (see MalaysiaTime.cs)
            var today = MalaysiaTime.Today();
            var firstDay = today.AddDays(1 - dayCount);
            var startUtc = MalaysiaTime.StartOf(firstDay);

            // These only build queries, like an Eloquent builder before ->get().
            // Nothing runs in the database until a ToListAsync() below.
            var events = db.VisitEvents.Where(e => e.CreatedAt >= startUtc);
            var pageViews = events.Where(e => e.Name == "page_view");

            // Page views per day: the database sends just the times, and C# sorts them
            // into Malaysian days. A personal site has a few thousand rows at most.
            var times = await pageViews.Select(e => new { e.CreatedAt, e.Landing }).ToListAsync();
            var byDay = times
                .GroupBy(e => MalaysiaTime.DateOf(e.CreatedAt))
                .ToDictionary(day => day.Key, day => (Visits: day.Count(e => e.Landing), PageViews: day.Count()));

            // One entry for every day, including quiet ones, so the chart has no gaps
            var daily = Enumerable.Range(0, dayCount)
                .Select(i => firstDay.AddDays(i))
                .Select(date =>
                {
                    var count = byDay.GetValueOrDefault(date); // (0, 0) on a day with no visits
                    return new DayCount(date, count.Visits, count.PageViews);
                })
                .ToList();

            // The rest is counted by the database itself (GROUP BY ... ORDER BY ... LIMIT 10),
            // like ->groupBy('path')->orderByDesc('views')->limit(10) in Eloquent
            var topPages = await pageViews
                .GroupBy(e => e.Path)
                .Select(page => new { Path = page.Key, Views = page.Count() })
                .OrderByDescending(row => row.Views)
                .ThenBy(row => row.Path)
                .Take(10)
                .ToListAsync();

            var referrers = await pageViews
                .Where(e => e.Referrer != null)
                .GroupBy(e => e.Referrer!)
                .Select(site => new { Site = site.Key, Visits = site.Count() })
                .OrderByDescending(row => row.Visits)
                .ThenBy(row => row.Site)
                .Take(10)
                .ToListAsync();

            var clicks = await events
                .Where(e => e.Name != "page_view")
                .GroupBy(e => e.Name)
                .Select(click => new { Name = click.Key, Count = click.Count() })
                .OrderByDescending(row => row.Count)
                .ToListAsync();

            // The latest visits, newest first: each one's first page, the website it came from and
            // the visitor's shortened IP address
            var recentVisits = await pageViews
                .Where(e => e.Landing)
                .OrderByDescending(e => e.CreatedAt)
                .ThenByDescending(e => e.Id)
                .Take(RecentVisitCount)
                .Select(e => new RecentVisit(e.CreatedAt, e.Path, e.Referrer, e.ShortenedIp))
                .ToListAsync();

            return Results.Ok(new StatsResponse(
                Days: dayCount,
                From: firstDay,
                To: today,
                Visits: times.Count(e => e.Landing),
                PageViews: times.Count,
                Daily: daily,
                TopPages: topPages.Select(row => new PageCount(row.Path, row.Views)).ToList(),
                Referrers: referrers.Select(row => new SiteCount(row.Site, row.Visits)).ToList(),
                Clicks: clicks.Select(row => new EventCount(row.Name, row.Count)).ToList(),
                RecentVisits: recentVisits));
        }).RequireAuthorization(SiteOwner.Policy);

        return app;
    }

    // "/Projects/" becomes "/projects". Null if it doesn't look like a page path.
    private static string? NormalizePath(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        var clean = path.ToLowerInvariant();
        if (clean.Length > 1)
        {
            clean = clean.TrimEnd('/');
        }
        return PathPattern().IsMatch(clean) ? clean : null;
    }

    // "www.LinkedIn.com" becomes "linkedin.com". Null if it isn't a website name.
    private static string? NormalizeSite(string? site)
    {
        if (string.IsNullOrWhiteSpace(site))
        {
            return null;
        }

        var clean = site.Trim().ToLowerInvariant();
        if (clean.StartsWith("www.", StringComparison.Ordinal))
        {
            clean = clean[4..];
        }
        return clean.Length <= 100 && SitePattern().IsMatch(clean) ? clean : null;
    }

    // A slash, then up to 99 lowercase letters, digits, hyphens or slashes
    [GeneratedRegex("^/[a-z0-9/-]{0,99}$")]
    private static partial Regex PathPattern();

    // Words of letters, digits and hyphens joined by dots: linkedin.com, google.com.my
    [GeneratedRegex(@"^[a-z0-9-]+(\.[a-z0-9-]+)+$")]
    private static partial Regex SitePattern();
}
