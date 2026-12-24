using System.Numerics;
using Xui.Apps.DemoApp.Pages.FaceModels;
using Xui.Apps.DemoApp.Pages.FaceScan;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>Geometric limits in the shared, tilted lens plane, in millimeters.</summary>
internal sealed class MaskLenses
{
    internal const int Rays = 48;
    internal const float HalfWidth = 65, HalfHeight = 30;
    internal const float EyeRadius = 11, Relief = 12, IgnoreRadius = EyeRadius + 8;
    private const float Depth = EyeRadius + Relief, Clearance = 2;
    internal enum Limit { Envelope, Skin, Brow }
    internal readonly record struct Sample(Vector3 Point, Limit Stop);
    internal LensPlane Plane { get; }
    internal Sample[][] Eyes { get; } = new Sample[2][];

    internal MaskLenses(MaskContours plan, CancellationToken token)
    {
        var (sin, cos) = MathF.SinCos(10 * MathF.PI / 180);
        var gaze = new Vector3(0, -sin, cos);
        Plane = new(Depth * gaze, Vector3.UnitX, new(0, cos, sin), gaze);
        var mesh = plan.Surface;
        var local = new Vector3[HeadSurface.Count];
        foreach (int i in mesh.Active)
        {
            var p = mesh.Nodes[i].Point;
            local[i] = new(p.X, Vector3.Dot(p, Plane.Up), Vector3.Dot(p, gaze));
        }

        for (int eye = 0; eye < 2; eye++)
        {
            int side = eye == 0 ? -1 : 1;
            float half = mesh.EyeHalfSpan;
            var center = new Vector3(side * half, 0, 0);
            var samples = Eyes[eye] = new Sample[Rays];
            var brow = new List<HeadSurface.Triangle>();
            foreach (var t in mesh.Faces)
            {
                var a = local[t.A] - center;
                var b = local[t.B] - center;
                var c = local[t.C] - center;
                var low = Vector3.Min(a, Vector3.Min(b, c));
                var high = Vector3.Max(a, Vector3.Max(b, c));
                if (high.Y <= 0 || low.Y > HalfHeight || high.Z <= 0 || low.Z > Depth ||
                    low.X > HalfWidth || high.X < -HalfWidth ||
                    Math.Max(a.LengthSquared(), Math.Max(b.LengthSquared(), c.LengthSquared())) < IgnoreRadius * IgnoreRadius)
                    continue;
                brow.Add(t);
            }

            for (int i = 0; i < Rays; i++)
            {
                token.ThrowIfCancellationRequested();
                // Clockwise from twelve, positive horizontal component toward the temple.
                var (x, y) = MathF.SinCos(i * MathF.Tau / Rays);
                if (Math.Abs(x) < 1e-6f) x = 0;
                if (Math.Abs(y) < 1e-6f) y = 0;
                var dir = new Vector2(side * x, y);
                float r = Envelope(half, x, y);
                var stop = Limit.Envelope;
                if (y > 0)
                {
                    var normal = new Vector3(-dir.Y, dir.X, 0);
                    var radial = new Vector3(dir, 0);
                    foreach (var t in brow)
                    {
                        var a = local[t.A] - center;
                        var b = local[t.B] - center;
                        var c = local[t.C] - center;
                        float u = Vector3.Dot(a, normal), v = Vector3.Dot(b, normal), w = Vector3.Dot(c, normal);
                        if (u > 0 && v > 0 && w > 0 || u < 0 && v < 0 && w < 0) continue;
                        Vector3 Section(Vector3 p, float lateral) => new(Vector3.Dot(p, radial), lateral, p.Z);
                        float hit = BrowLimit(Section(a, u), Section(b, v), Section(c, w));
                        if (hit < r) (r, stop) = (hit, Limit.Brow);
                    }
                }
                var origin = Plane.Origin + center;
                var ray = Plane.Across * dir.X + Plane.Up * dir.Y;
                float clear = ClearRadius(plan.Profile, origin, ray, r);
                if (clear < r) (r, stop) = (clear, Limit.Skin);
                samples[i] = new(origin + ray * r, stop);
            }
        }
    }

    // Half a fourth-power superellipse at the temple. Toward the nose the
    // midplane is the only horizontal cap, even for an asymmetric scan.
    internal static float Envelope(float halfIpd, float x, float y)
    {
        if (x < 0) return Math.Min(halfIpd / -x, HalfHeight / Math.Abs(y));
        float a = x / Math.Max(.01f, HalfWidth - halfIpd), b = y / HalfHeight;
        return 1 / MathF.Sqrt(MathF.Sqrt(a * a * a * a + b * b * b * b));
    }

    // Distance to the nearest measured triangle can decrease by at most the
    // length of the step. Stop just outside the 2 mm offset, including on slopes.
    internal static float ClearRadius(SurfaceProfile face, Vector3 origin, Vector3 ray, float cap)
    {
        float r = 0;
        while (r < cap)
        {
            var point = origin + r * ray;
            float gap = face.Closest(point, 4) is { } hit ? Vector3.Distance(point, hit) : 4;
            if (gap <= Clearance + .02f) break;
            r = Math.Min(cap, r + gap - Clearance);
        }
        return r;
    }

    // Intersect a triangle with the plane swept by the moving sightline.
    // X is radial travel, Y is lateral offset, Z is distance along the gaze.
    // The projected radius varies monotonically on each line segment, so
    // only its endpoints and cuts at the exclusion sphere and lens matter.
    internal static float BrowLimit(Vector3 a, Vector3 b, Vector3 c)
    {
        float best = float.PositiveInfinity;
        Vector2? first = null;
        Cross(a, b); Cross(b, c); Cross(c, a);
        return best;

        void Cross(Vector3 p, Vector3 q)
        {
            // Count a vertex on the meridian once, on its outgoing edge.
            if (p.Y != 0 && (q.Y == 0 || (p.Y < 0) == (q.Y < 0))) return;
            var v = p.Y == 0 ? p : Vector3.Lerp(p, q, p.Y / (p.Y - q.Y));
            var end = new Vector2(v.X, v.Z);
            if (first is not { } start)
            {
                first = end;
                if (end.X >= 0 && end.Y > 0 && end.Y <= Depth && end.LengthSquared() >= IgnoreRadius * IgnoreRadius)
                    best = Depth * end.X / end.Y;
                return;
            }
            var d = end - start;
            Check(0); Check(1);
            if (d.X != 0) Check(-start.X / d.X);
            if (d.Y != 0) Check((Depth - start.Y) / d.Y);
            float length = d.LengthSquared();
            float dot = Vector2.Dot(start, d);
            float disc = dot * dot - length * (start.LengthSquared() - IgnoreRadius * IgnoreRadius);
            if (length > 1e-9f && disc >= 0)
            {
                Check((-dot - MathF.Sqrt(disc)) / length);
                Check((-dot + MathF.Sqrt(disc)) / length);
            }

            void Check(float t)
            {
                if (t < 0 || t > 1) return;
                var p = start + t * d;
                if (p.X < -.0001f || p.Y <= 0 || p.Y > Depth + .0001f ||
                    p.LengthSquared() < IgnoreRadius * IgnoreRadius - .001f) return;
                best = Math.Min(best, Depth * Math.Max(0, p.X) / p.Y);
            }
        }
    }
}
