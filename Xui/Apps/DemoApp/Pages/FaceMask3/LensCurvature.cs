using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>Round the fitted outline inward in the shared lens plane, in mm.</summary>
internal static class LensCurvature
{
    internal const float Radius = 70;
    private const float JoinRadius = 10;
    private const int Count = MaskLenses.Steps;

    // Canonical clockwise order from twelve toward the temple. The plane
    // transform mirrors this order for the other eye only after fitting.
    private static readonly Vector2[] Directions = Enumerable.Range(0, Count)
        .Select(i => new Vector2(MathF.Sin(i * MathF.Tau / Count), MathF.Cos(i * MathF.Tau / Count))).ToArray();

    internal static void Apply(float[] radii, Vector2? dip)
    {
        var rim = new Vector2[Count];
        int start = 0;
        float nearest = float.PositiveInfinity;
        for (int i = 0; i < Count; i++)
        {
            rim[i] = Directions[i] * radii[i];
            if (dip is not { } p) continue;
            float d = Vector2.DistanceSquared(p, rim[i]);
            if (d < nearest) (nearest, start) = (d, i);
        }

        // Find the farthest center along each direction whose 70 mm disk
        // still encloses the whole rim. Solve |t*u - p|² <= R² for t.
        var enclosing = new Vector2[Count];
        for (int i = 0; i < Count; i++)
        {
            var u = Directions[i];
            float reach = float.PositiveInfinity;
            foreach (var p in rim)
                reach = Math.Min(reach, Exit(p, u, Radius));
            enclosing[i] = u * reach;
        }

        // Walk both ways from the dip. At a dent, move the nearest enclosing
        // arc inward until it touches this sample. Its disk now caps the
        // sample's radius. Use the same input rim for both sweeps.
        var centers = new Vector2[Count];
        for (int step = 0; step < Count; step++)
        {
            int offset = (step + 1) / 2;
            int i = (start + (step % 2 == 0 ? -offset : offset) + Count) % Count;
            var p = rim[i];
            var best = enclosing[0];
            float farthest = 0;
            foreach (var c in enclosing)
            {
                float d = Vector2.DistanceSquared(p, c);
                if (d > farthest) (farthest, best) = (d, c);
            }
            var center = p + Radius * Vector2.Normalize(best - p);
            // A very narrow aperture still has to contain the gaze center.
            centers[i] = center.LengthSquared() < Radius * Radius ? center : p - Radius * Directions[i];
        }

        RoundJoins(centers, radii);
    }

    private static void RoundJoins(Vector2[] centers, float[] radii)
    {
        // Roll a small circle inside the intersection to round the joins.
        // Its center follows the intersection of the inset disks. Offsetting
        // that path back out gives 70 mm arcs and tangent circular fillets.
        float fillet = Math.Min(JoinRadius, (Radius - MathF.Sqrt(centers.Max(c => c.LengthSquared()))) * .8f);
        if (fillet <= 0)
        {
            Array.Clear(radii);
            return;
        }

        float inset = Radius - fillet;
        Span<Vector2> corners = stackalloc Vector2[Count];
        int count = InsetCorners(centers, inset, corners);

        for (int i = 0; i < Count; i++)
        {
            var u = Directions[i];
            float reach = float.PositiveInfinity;
            var limiting = default(Vector2);
            foreach (var c in centers)
            {
                float r = Exit(c, u, Radius);
                if (r < reach) (reach, limiting) = (r, c);
            }
            // A rolling circle tangent here must fit every original disk.
            // Otherwise it pivots about a corner of the inset intersection.
            var pivot = Vector2.Lerp(limiting, reach * u, inset / Radius);
            foreach (var c in centers)
            {
                if (Vector2.DistanceSquared(pivot, c) <= inset * inset + .002f) continue;
                reach = 0;
                foreach (var corner in corners[..count])
                    reach = Math.Max(reach, Exit(corner, u, fillet));
                break;
            }
            radii[i] = Math.Min(radii[i], reach);
        }
    }

    private static int InsetCorners(Vector2[] centers, float inset, Span<Vector2> corners)
    {
        int count = 0;
        foreach (var c in centers)
        {
            // Clip the arc of c against every other inset disk. Each
            // allowed interval is shorter than a semicircle. Center the
            // first interval on zero so none can wrap inside it.
            var axis = Vector2.Zero;
            float from = -MathF.PI, to = MathF.PI;
            foreach (var other in centers)
            {
                var d = other - c;
                if (d == default) continue;
                if (axis == default) axis = Vector2.Normalize(d);
                float angle = MathF.Atan2(axis.X * d.Y - axis.Y * d.X, Vector2.Dot(axis, d));
                float half = MathF.Acos(Math.Min(1, d.Length() / (2 * inset)));
                from = Math.Max(from, angle - half);
                to = Math.Min(to, angle + half);
                if (from > to) break;
            }
            if (from > to || axis == default) continue;
            var (sin, cos) = MathF.SinCos(to);
            corners[count++] = c + inset * new Vector2(cos * axis.X - sin * axis.Y, sin * axis.X + cos * axis.Y);
        }
        return count;
    }

    private static float Exit(Vector2 center, Vector2 ray, float radius)
    {
        float along = Vector2.Dot(ray, center);
        float across = ray.X * center.Y - ray.Y * center.X;
        float square = radius * radius - across * across;
        return square < 0 ? 0 : along + MathF.Sqrt(square);
    }
}
