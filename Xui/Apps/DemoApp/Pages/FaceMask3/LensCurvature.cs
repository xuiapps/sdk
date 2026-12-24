using System.Numerics;
using System.Runtime.InteropServices;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>Limit the brow before fitting the lens spline, in lens-plane mm.</summary>
internal static class LensCurvature
{
    internal const float Radius = 250;
    private const int Count = MaskLenses.Steps;

    // Canonical clockwise order from twelve toward the temple. Negative
    // indices approach twelve from the nose, mirrored for the other eye.
    private static readonly Vector2[] Directions = Enumerable.Range(0, Count)
        .Select(i => new Vector2(MathF.Sin(i * MathF.Tau / Count), MathF.Cos(i * MathF.Tau / Count))).ToArray();
    private static int Wrap(int i) => (i + Count) % Count;

    internal static (int Start, int End) Brow(float[] hard, Vector2? dip)
    {
        Vector2 At(int i) => Directions[Wrap(i)] * hard[Wrap(i)];

        // Average the tangent across one diagnostic spoke (7.5 degrees)
        // so tiny steps in the measured limits don't pick the endpoints.
        int Find(int center, Vector2 tangent, Vector2 target)
        {
            const int span = Count / (2 * MaskLenses.Rays);
            int best = center;
            float score = float.PositiveInfinity;
            for (int i = center - Count / 12; i <= center + Count / 12; i++)
            {
                var direction = Vector2.Normalize(At(i + span) - At(i - span));
                float error = Vector2.Distance(direction, tangent);
                float cost = Vector2.Distance(At(i), target) + 30 * error;
                if (cost < score) (score, best) = (cost, i);
            }
            return best;
        }

        return (Find(-Count / 4, Vector2.UnitY, dip ?? At(-Count / 4)),
                Find(Count / 4, -Vector2.UnitY, At(Count / 4)));
    }

    internal static float[] Limit(float[] hard, Vector2? dip)
    {
        var limits = (float[])hard.Clone();
        if (hard.Min() <= 0) return limits;
        var (start, end) = Brow(hard, dip);
        Span<Vector2> brow = stackalloc Vector2[end - start + 1];
        for (int i = start; i <= end; i++)
            brow[i - start] = Directions[Wrap(i)] * hard[Wrap(i)];

        // Along each direction find the farthest center whose 250 mm disk
        // encloses the measured brow. Solve |t*u - p|² <= R² for t.
        Span<Vector2> enclosing = stackalloc Vector2[Count];
        for (int i = 0; i < Count; i++)
        {
            float reach = Radius;
            foreach (var p in brow)
                reach = Math.Min(reach, Exit(p, Directions[i]));
            enclosing[i] = Directions[i] * reach;
        }

        // Bring the nearest enclosing arc inward to touch each constraint.
        // Intersect these disks only between the two tangents. Use the
        // original measurements for every arc, never a previously cut limit.
        foreach (var p in brow)
        {
            float farthest = 0;
            var best = default(Vector2);
            foreach (var c in enclosing)
            {
                float d = Vector2.DistanceSquared(p, c);
                if (d > farthest) (farthest, best) = (d, c);
            }
            // The upper arc turns from nasal through up to temporal.
            var normal = p - best;
            normal.Y = Math.Max(0, normal.Y);
            if (normal == default) normal = p;
            var center = p - Radius * Vector2.Normalize(normal);
            if (center.LengthSquared() >= Radius * Radius)
                center = p - Radius * Vector2.Normalize(p);
            for (int j = start; j <= end; j++)
            {
                int i = Wrap(j);
                limits[i] = Math.Min(limits[i], Exit(center, Directions[i]));
            }
        }
        return limits;
    }

    private static float Exit(Vector2 center, Vector2 ray)
    {
        // The large radius makes the sag between adjacent samples tiny.
        // Keep precision through the root and account for rounded unit rays.
        NFloat x = ray.X, y = ray.Y;
        NFloat lengthSquared = x * x + y * y;
        var along = x * center.X + y * center.Y;
        var across = x * center.Y - y * center.X;
        var discriminant = lengthSquared * (Radius * Radius) - across * across;
        return (float)((along + NFloat.Sqrt(NFloat.Max(0, discriminant))) / lengthSquared);
    }
}
