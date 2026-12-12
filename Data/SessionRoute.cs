namespace CyPersonalWebsite.Api.Data;

// A run's or hike's route. One row in "session_routes", at most one per session, deleted with it.
// The site reads the GPX file on the phone and sends every point; the API works out the totals and km
// splits from all of them (see Data/SessionRoutes.cs), then keeps only the points it needs to draw the
// line: a few hundred instead of thousands. The file itself is never sent or kept, so nothing else in it
// (heart rate, the device, the exact second it started) is stored.
//
// The points are four lists of whole numbers, one entry per point, kept as Postgres integer arrays
// (integer[]). Whole numbers keep a row small and exact: an 80-minute hike is about 200 points, 3 KB.
public class SessionRoute
{
    // The session it belongs to, which is also this row's primary key: one route per session
    public int SessionId { get; set; }

    // Each point's latitude and longitude in millionths of a degree (3.075451 is 3075451). That's about
    // 10 cm, finer than any phone or watch GPS.
    public int[] LatE6 { get; set; } = [];
    public int[] LonE6 { get; set; } = [];

    // Each point's height in decimetres (119.4 m is 1194), or null when the file had no heights
    public int[]? EleDm { get; set; }

    // Each point's time in seconds since the session started, or null when the file had no times
    // (a route drawn on a map rather than recorded)
    public int[]? Seconds { get; set; }

    // The km splits, worked out from every point before thinning: each kilometre's time in seconds (empty
    // without times) and metres climbed. The last one is the part after the last whole kilometre, if any,
    // so a 6.21 km hike has 7 of each.
    public int[] SplitSeconds { get; set; } = [];
    public int[] SplitClimbM { get; set; } = [];

    // The quickest the route covered 1 km, 5 km and 10 km anywhere along it, in seconds (see
    // SessionRoutes.EffortDistancesM), worked out from every point. 0 where the route is shorter than
    // that distance; empty when it has no times. A run's fastest-1K, 5K and 10K records come from these.
    public int[] BestEffortSeconds { get; set; } = [];

    // How many points the site sent, before thinning
    public int SentPoints { get; set; }
}
