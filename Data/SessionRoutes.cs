namespace CyPersonalWebsite.Api.Data;

// The sums and checks for a run's or hike's route (see Data/SessionRoute.cs), like a small service class
// in Laravel. Everything here is plain arithmetic on the points, with no database, so it's easy to test.
//
// A point comes from the site as four numbers: [latitude, longitude, height in metres, seconds since the
// start]. The height is null when the file has none, and so is the time; it's all or nothing for each.
public static class SessionRoutes
{
    // 100,000 points is almost 28 hours at one a second, more than any run or hike the API accepts
    public const int MaxPoints = 100_000;

    // Height changes smaller than this are GPS wobble, not climbing. Checked on a Zepp hike: 2 m gives
    // 349 m up where Zepp says 347 m, and the distance 3.36 km where Zepp says 3.35 km.
    private const double ClimbStepM = 2;

    // Thinning keeps the line within this many metres of the full route
    private const double ThinToleranceM = 2;

    // The mean radius of the Earth, in metres
    private const double EarthRadiusM = 6_371_008.8;

    // What a route adds up to, and the row to save
    public sealed record Built(SessionRoute Row, int DistanceM, int? ElevationGainM, int? LastSecond);

    // What's wrong with the points, as one message for the "route" field, or null when they're fine
    public static string? Problem(List<double?[]> points)
    {
        if (points.Count is < 2 or > MaxPoints)
        {
            return $"A route has between 2 and {MaxPoints:N0} points.";
        }

        var withHeight = 0;
        var withTime = 0;
        double previousSecond = 0;
        foreach (var point in points)
        {
            if (point is not { Length: 4 }
                || point[0] is not (>= -90 and <= 90)
                || point[1] is not (>= -180 and <= 180))
            {
                return "Each point is [latitude, longitude, height, seconds], with a real place.";
            }
            if (point[2] is double height)
            {
                if (height is < -500 or > 9_000)
                {
                    return "A height is from -500 to 9,000 m.";
                }
                withHeight++;
            }
            if (point[3] is double second)
            {
                if (second < previousSecond || second > 86_400)
                {
                    return "The times go forward, from 0 up to 24 hours after the start.";
                }
                previousSecond = second;
                withTime++;
            }
        }

        if (withHeight != 0 && withHeight != points.Count)
        {
            return "Give every point a height, or none.";
        }
        if (withTime != 0 && withTime != points.Count)
        {
            return "Give every point a time, or none.";
        }
        return null;
    }

    // Adds up a route that passed Problem, and thins it for saving. The distance and the climb come from
    // every point; only the saved line is thinned.
    public static Built Build(List<double?[]> points)
    {
        var hasHeights = points[0][2] is not null;
        var hasTimes = points[0][3] is not null;

        var distance = 0.0;
        // The climb: a step only counts once the height has moved ClimbStepM from the last counted
        // height, up or down, so wobble around one height adds nothing
        var climb = 0.0;
        var reference = points[0][2] ?? 0;
        var splitSeconds = new List<int>();
        var splitClimb = new List<double> { 0 };
        var lastSplitSecond = 0.0;

        for (var i = 1; i < points.Count; i++)
        {
            var step = DistanceM(points[i - 1], points[i]);
            var before = distance;
            distance += step;

            // Every whole kilometre passed on this step closes a split. Its time is worked out between the
            // two points, in proportion to how far along the step the kilometre mark falls.
            for (var mark = (Math.Floor(before / 1000) + 1) * 1000; mark <= distance; mark += 1000)
            {
                if (hasTimes)
                {
                    var t0 = points[i - 1][3]!.Value;
                    var t1 = points[i][3]!.Value;
                    var at = step > 0 ? t0 + (t1 - t0) * (mark - before) / step : t1;
                    splitSeconds.Add((int)Math.Round(at - lastSplitSecond));
                    lastSplitSecond = at;
                }
                splitClimb.Add(0);
            }

            if (hasHeights)
            {
                var height = points[i][2]!.Value;
                if (height - reference >= ClimbStepM)
                {
                    climb += height - reference;
                    // Counted in the split this point is in
                    splitClimb[^1] += height - reference;
                    reference = height;
                }
                else if (reference - height >= ClimbStepM)
                {
                    reference = height;
                }
            }
        }

        // The part after the last whole kilometre is a split of its own, unless it's under a metre
        var leftOver = distance - Math.Floor(distance / 1000) * 1000;
        if (leftOver >= 1)
        {
            if (hasTimes)
            {
                splitSeconds.Add((int)Math.Round(points[^1][3]!.Value - lastSplitSecond));
            }
        }
        else
        {
            // No part left over: the split opened at the last kilometre mark is empty
            splitClimb.RemoveAt(splitClimb.Count - 1);
        }

        var kept = Thin(points);
        var row = new SessionRoute
        {
            LatE6 = kept.Select(p => (int)Math.Round(p[0]!.Value * 1_000_000)).ToArray(),
            LonE6 = kept.Select(p => (int)Math.Round(p[1]!.Value * 1_000_000)).ToArray(),
            EleDm = hasHeights ? kept.Select(p => (int)Math.Round(p[2]!.Value * 10)).ToArray() : null,
            Seconds = hasTimes ? kept.Select(p => (int)Math.Round(p[3]!.Value)).ToArray() : null,
            SplitSeconds = splitSeconds.ToArray(),
            SplitClimbM = splitClimb.Select(m => (int)Math.Round(m)).ToArray(),
            SentPoints = points.Count,
        };

        return new Built(
            row,
            (int)Math.Round(distance),
            hasHeights ? (int)Math.Round(climb) : null,
            hasTimes ? (int)Math.Round(points[^1][3]!.Value) : null);
    }

    // The distance between two points along the Earth's surface (the haversine formula), in metres
    private static double DistanceM(double?[] a, double?[] b)
    {
        var lat1 = Radians(a[0]!.Value);
        var lat2 = Radians(b[0]!.Value);
        var dLat = lat2 - lat1;
        var dLon = Radians(b[1]!.Value - a[1]!.Value);
        var h = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
            + Math.Cos(lat1) * Math.Cos(lat2) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * EarthRadiusM * Math.Asin(Math.Min(1, Math.Sqrt(h)));
    }

    private static double Radians(double degrees) => degrees * Math.PI / 180;

    // The points worth keeping to draw the line (the Douglas-Peucker method): start with the first and
    // last, then keep adding the point furthest from the line between two kept ones, until every left-out
    // point is within ThinToleranceM of the line. Straight stretches shrink to their ends; bends keep
    // their shape. A loop is a stack instead of recursion, so a long route can't overflow it.
    private static List<double?[]> Thin(List<double?[]> points)
    {
        // Metres east and north of the first point. Over a route's few kilometres the Earth is flat
        // enough for this.
        var lat0 = points[0][0]!.Value;
        var lon0 = points[0][1]!.Value;
        var metresPerDegreeLon = Math.Cos(Radians(lat0)) * EarthRadiusM * Math.PI / 180;
        var metresPerDegreeLat = EarthRadiusM * Math.PI / 180;
        var x = points.Select(p => (p[1]!.Value - lon0) * metresPerDegreeLon).ToArray();
        var y = points.Select(p => (p[0]!.Value - lat0) * metresPerDegreeLat).ToArray();

        var keep = new bool[points.Count];
        keep[0] = true;
        keep[^1] = true;
        var stack = new Stack<(int From, int To)>();
        stack.Push((0, points.Count - 1));
        while (stack.Count > 0)
        {
            var (from, to) = stack.Pop();
            var furthest = -1;
            var furthestM = ThinToleranceM;
            for (var i = from + 1; i < to; i++)
            {
                var off = OffLineM(x[i], y[i], x[from], y[from], x[to], y[to]);
                if (off > furthestM)
                {
                    furthest = i;
                    furthestM = off;
                }
            }
            if (furthest >= 0)
            {
                keep[furthest] = true;
                stack.Push((from, furthest));
                stack.Push((furthest, to));
            }
        }

        return points.Where((_, i) => keep[i]).ToList();
    }

    // How far a point is from the stretch between two others, in metres
    private static double OffLineM(double px, double py, double ax, double ay, double bx, double by)
    {
        var dx = bx - ax;
        var dy = by - ay;
        var lengthSquared = dx * dx + dy * dy;
        if (lengthSquared == 0)
        {
            return Math.Sqrt((px - ax) * (px - ax) + (py - ay) * (py - ay));
        }
        var t = Math.Clamp(((px - ax) * dx + (py - ay) * dy) / lengthSquared, 0, 1);
        var cx = ax + t * dx;
        var cy = ay + t * dy;
        return Math.Sqrt((px - cx) * (px - cx) + (py - cy) * (py - cy));
    }
}
