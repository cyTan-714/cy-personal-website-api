namespace CyPersonalWebsite.Api.Data;

// Small sums on the Earth's surface that routes and privacy zones share
public static class Geo
{
    // The mean radius of the Earth, in metres
    public const double EarthRadiusM = 6_371_008.8;

    public static double Radians(double degrees) => degrees * Math.PI / 180;

    // The distance between two places along the Earth's surface (the haversine formula), in metres
    public static double DistanceM(double lat1, double lon1, double lat2, double lon2)
    {
        var a = Radians(lat1);
        var b = Radians(lat2);
        var dLat = b - a;
        var dLon = Radians(lon2 - lon1);
        var h = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
            + Math.Cos(a) * Math.Cos(b) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * EarthRadiusM * Math.Asin(Math.Min(1, Math.Sqrt(h)));
    }

    // Turns degrees into metres east (x) and north (y) of a starting place, and back. Over the few
    // kilometres of a run or hike the Earth is flat enough for this, and flat sums are much simpler.
    public sealed class Flat(double lat0, double lon0)
    {
        private readonly double metresPerDegreeLat = EarthRadiusM * Math.PI / 180;
        private readonly double metresPerDegreeLon = Math.Cos(Radians(lat0)) * EarthRadiusM * Math.PI / 180;

        public (double X, double Y) ToMetres(double lat, double lon) =>
            ((lon - lon0) * metresPerDegreeLon, (lat - lat0) * metresPerDegreeLat);

        public (double Lat, double Lon) ToDegrees(double x, double y) =>
            (lat0 + y / metresPerDegreeLat, lon0 + x / metresPerDegreeLon);
    }

    // Which points of a line are worth keeping to draw it within toleranceM metres (the Douglas-Peucker
    // method): start with the first and last, then keep adding the point furthest from the line between
    // two kept ones, until every left-out point is within the tolerance. Straight stretches shrink to their
    // ends; bends keep their shape. A loop with a stack instead of recursion, so a long route can't
    // overflow it. x and y are in metres (see Flat).
    public static bool[] KeepForShape(IReadOnlyList<double> x, IReadOnlyList<double> y, double toleranceM)
    {
        var keep = new bool[x.Count];
        if (x.Count == 0)
        {
            return keep;
        }
        keep[0] = true;
        keep[^1] = true;
        var stack = new Stack<(int From, int To)>();
        stack.Push((0, x.Count - 1));
        while (stack.Count > 0)
        {
            var (from, to) = stack.Pop();
            var furthest = -1;
            var furthestM = toleranceM;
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
        return keep;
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
