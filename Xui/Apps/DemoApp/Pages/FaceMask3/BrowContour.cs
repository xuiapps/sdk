using System.Numerics;
using Xui.Apps.DemoApp.Pages.FaceScan;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>Inner brow in lens coordinates, starting at the nose and moving toward the temple.</summary>
internal sealed record BrowContour(int Level, Vector2[] Points)
{
    internal static BrowContour? Find(MaskContours.Segment[][] sections, LensPlane plane,
        Vector3 origin, Vector3 outward, float halfIpd)
    {
        // Sample only the skin behind the glass. The visible white lines
        // also include the same offsets in front of it, across the nose.
        Vector2 Local(Vector3 p) => new(Vector3.Dot(p - origin, outward), Vector3.Dot(p - origin, plane.Up));
        float Crossing(int mm, Vector2 ray)
        {
            float nearest = float.PositiveInfinity;
            var perpendicular = new Vector2(-ray.Y, ray.X);
            foreach (var (a, b) in sections[mm])
            {
                if (Vector3.Dot(a - origin, plane.Normal) >= 0) continue;
                var p = Local(a);
                var q = Local(b);
                float u = Vector2.Dot(p, perpendicular), v = Vector2.Dot(q, perpendicular);
                if (u * v > 0 || u == v) continue;
                var hit = Vector2.Lerp(p, q, u / (u - v));
                float r = Vector2.Dot(hit, ray);
                if (r > 0 && hit.X >= -halfIpd) nearest = Math.Min(nearest, r);
            }
            return nearest;
        }

        // Register the measured curve to the 3 mm section on the nasal
        // horizontal. Preserve its bend by translating the whole arc.
        float anchor = Crossing(3, -Vector2.UnitX);
        if (!float.IsFinite(anchor)) return null;
        foreach (int mm in (ReadOnlySpan<int>)[7, 8, 6])
        {
            var samples = new List<Vector2>();
            // 3.75 degree steps from the nasal horizontal up to 60 degrees.
            for (int i = 0; i <= 16; i++)
            {
                var (sin, cos) = MathF.SinCos(i * MathF.Tau / (2 * MaskLenses.Rays));
                var ray = new Vector2(-cos, sin);
                float r = Crossing(mm, ray);
                if (!float.IsFinite(r)) break;
                var point = r * ray;
                if (i > 0 && Vector2.Distance(samples[^1], point) > 5) break;
                samples.Add(point);
            }
            if (samples.Count < 6) continue;
            float shift = anchor + samples[0].X;
            if (shift < 0 || shift > 6) continue;

            // Low-pass the shape before looking for the turn. A run that
            // only climbs the nose wall cannot supply a brow tangent.
            var points = new List<Vector2> { new(-anchor, 0) };
            int turn = 0;
            for (int i = 1; i + 1 < samples.Count; i++)
            {
                var p = (samples[i - 1] + 2 * samples[i] + samples[i + 1]) / 4 - shift * Vector2.UnitX;
                if (p.Y >= MaskLenses.HalfHeight - 2) break;
                if (p.X < points[turn].X) turn = i;
                points.Add(p);
                if (p.X - points[turn].X >= 8) break;
            }
            if (points.Count - turn < 4 || points[^1].X - points[turn].X < 5) continue;
            var tangent = points[^1] - points[^3];
            if (tangent.X < 1 || tangent.Y < -.25f * tangent.X || tangent.Y > tangent.X) continue;
            return new(mm, points.ToArray());
        }
        return null;
    }
}
