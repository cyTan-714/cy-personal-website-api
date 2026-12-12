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

    // The distances a run's fastest stretch is timed over, for its records: 1 km, 5 km and 10 km.
    // BestEffortSeconds keeps one number for each, in this order.
    public static readonly int[] EffortDistancesM = [1000, 5000, 10_000];

    // Height changes smaller than this are GPS wobble, not climbing. Checked on a Zepp hike: 2 m gives
    // 349 m up where Zepp says 347 m, and the distance 3.36 km where Zepp says 3.35 km.
    private const double ClimbStepM = 2;

    // Thinning keeps the line within this many metres of the full route
    private const double ThinToleranceM = 2;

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

    // Adds up a route that passed Problem, and thins it for saving. The distance, the climb, the splits
    // and the fastest stretches come from every point; only the saved line is thinned.
    public static Built Build(List<double?[]> points)
    {
        var hasHeights = points[0][2] is not null;
        var hasTimes = points[0][3] is not null;

        // How far along the route each point is, in metres
        var along = new double[points.Count];
        // The climb: a step only counts once the height has moved ClimbStepM from the last counted
        // height, up or down, so wobble around one height adds nothing
        var climb = 0.0;
        var reference = points[0][2] ?? 0;
        var splitSeconds = new List<int>();
        var splitClimb = new List<double> { 0 };
        var lastSplitSecond = 0.0;

        for (var i = 1; i < points.Count; i++)
        {
            var step = Geo.DistanceM(points[i - 1][0]!.Value, points[i - 1][1]!.Value, points[i][0]!.Value, points[i][1]!.Value);
            var before = along[i - 1];
            along[i] = before + step;

            // Every whole kilometre passed on this step closes a split. Its time is worked out between the
            // two points, in proportion to how far along the step the kilometre mark falls.
            for (var mark = (Math.Floor(before / 1000) + 1) * 1000; mark <= along[i]; mark += 1000)
            {
                if (hasTimes)
                {
                    var at = TimeAt(points, along, i - 1, mark);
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

        var distance = along[^1];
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

        // The line to keep: the points within ThinToleranceM of the full route
        var flat = new Geo.Flat(points[0][0]!.Value, points[0][1]!.Value);
        var metres = points.Select(p => flat.ToMetres(p[0]!.Value, p[1]!.Value)).ToList();
        var keep = Geo.KeepForShape(metres.Select(m => m.X).ToList(), metres.Select(m => m.Y).ToList(), ThinToleranceM);
        var kept = points.Where((_, i) => keep[i]).ToList();

        var row = new SessionRoute
        {
            LatE6 = kept.Select(p => (int)Math.Round(p[0]!.Value * 1_000_000)).ToArray(),
            LonE6 = kept.Select(p => (int)Math.Round(p[1]!.Value * 1_000_000)).ToArray(),
            EleDm = hasHeights ? kept.Select(p => (int)Math.Round(p[2]!.Value * 10)).ToArray() : null,
            Seconds = hasTimes ? kept.Select(p => (int)Math.Round(p[3]!.Value)).ToArray() : null,
            SplitSeconds = splitSeconds.ToArray(),
            SplitClimbM = splitClimb.Select(m => (int)Math.Round(m)).ToArray(),
            BestEffortSeconds = hasTimes
                ? EffortDistancesM.Select(target => FastestSeconds(points, along, target)).ToArray()
                : [],
            SentPoints = points.Count,
        };

        return new Built(
            row,
            (int)Math.Round(distance),
            hasHeights ? (int)Math.Round(climb) : null,
            hasTimes ? (int)Math.Round(points[^1][3]!.Value) : null);
    }

    // The time at a distance along the route that falls between point i and the next, worked out in
    // proportion between their two times
    private static double TimeAt(List<double?[]> points, double[] along, int i, double distance)
    {
        var t0 = points[i][3]!.Value;
        var t1 = points[i + 1][3]!.Value;
        var step = along[i + 1] - along[i];
        return step > 0 ? t0 + (t1 - t0) * (distance - along[i]) / step : t1;
    }

    // The quickest the route covered a distance anywhere along it, in whole seconds, or 0 when it's
    // shorter than that. Two fingers walk along the points: for each point as the end of the stretch,
    // the start is where the route was that distance earlier, which only ever moves forward, so it's
    // one pass however long the route.
    private static int FastestSeconds(List<double?[]> points, double[] along, int distanceM)
    {
        var fastest = double.MaxValue;
        var start = 0;
        for (var end = 0; end < points.Count; end++)
        {
            if (along[end] < distanceM)
            {
                continue;
            }
            var from = along[end] - distanceM;
            while (along[start + 1] <= from)
            {
                start++;
            }
            fastest = Math.Min(fastest, points[end][3]!.Value - TimeAt(points, along, start, from));
        }
        return fastest == double.MaxValue ? 0 : (int)Math.Round(fastest);
    }
}
