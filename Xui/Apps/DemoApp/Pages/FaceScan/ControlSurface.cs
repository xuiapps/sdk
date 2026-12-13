using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

/// <summary>Control-point intersections on the same supported triangles as the ellipse contours.</summary>
internal sealed class ControlSurface(MaskSurface? cloud = null)
{
    private readonly List<(Vector3 A, Vector3 B, Vector3 C)> triangles = [];
    public ControlSurface? LowConfidence { get; set; }
    public void Add(Vector3 a, Vector3 b, Vector3 c) => triangles.Add((a, b, c));

    public Vector3? Ray(Vector3 origin, Vector3 direction, float limit = float.PositiveInfinity)
    {
        Vector3? hit = null;
        foreach (var (a, b, c) in triangles)
        {
            var ab = b - a;
            var ac = c - a;
            var h = Vector3.Cross(direction, ac);
            float det = Vector3.Dot(ab, h);
            if (Math.Abs(det) < 1e-6f) continue;
            var delta = origin - a;
            float u = Vector3.Dot(delta, h) / det;
            if (u < -.0001f || u > 1.0001f) continue;
            var q = Vector3.Cross(delta, ab);
            float v = Vector3.Dot(direction, q) / det;
            if (v < -.0001f || u + v > 1.0001f) continue;
            float distance = Vector3.Dot(ac, q) / det;
            if (distance < -.001f || distance > limit) continue;
            hit = origin + direction * distance;
            limit = distance;
        }
        return hit ?? LowConfidence?.Ray(origin, direction, limit) ?? cloud?.AverageNearRay(origin, direction, limit);
    }

    public Vector3? Third(FaceGeometryPlan plan, Vector3 green, Vector3 blue, float t, float radiusFraction,
        EllipseContours.RimArc[] rim)
    {
        float Radius(Vector3 p) => MathF.Sqrt(RawDepthPoints.EllipticalRadiusSquared(plan.ToHead(p) - plan.Origin));
        float target = float.Lerp(Radius(green), Radius(blue), radiusFraction);
        Vector2 Fields(Vector3 p) => new(Radius(p) - target,
            (1 - t) * Vector3.Distance(p, green) - t * Vector3.Distance(p, blue));
        var guide = Vector3.Lerp(green, blue, t);
        // Several sheets can satisfy both distances. Prefer the branch already
        // traced by the ellipse guideline at this green-to-blue fraction.
        var arc = Array.Find(rim, arc => (arc.From == green && arc.To == blue) || (arc.From == blue && arc.To == green));
        float nearestFraction = .1f;
        if (arc is not null)
            foreach (var edge in arc.Segments)
            {
                var mid = (edge.A + edge.B) / 2;
                float dg = Vector3.Distance(mid, green);
                float error = Math.Abs(dg / (dg + Vector3.Distance(mid, blue)) - t);
                if (error < nearestFraction) { guide = mid; nearestFraction = error; }
            }
        Vector3? result = null;
        float best = float.PositiveInfinity;
        foreach (var (a, b, c) in triangles)
        {
            if (Math.Sign(green.X) * a.X < 0 && Math.Sign(green.X) * b.X < 0 && Math.Sign(green.X) * c.X < 0) continue;
            var fa = Fields(a);
            var fb = Fields(b);
            var fc = Fields(c);
            var min = Vector2.Min(fa, Vector2.Min(fb, fc));
            if (min.X > 1 || min.Y > 1) continue;
            var max = Vector2.Max(fa, Vector2.Max(fb, fc));
            if (max.X < -1 || max.Y < -1) continue;

            // Intersect the distance-ratio and radius level sets in barycentric coordinates.
            var ab = b - a;
            var ac = c - a;
            float u = 1f / 3, v = u;
            for (int k = 0; k < 6; k++)
            {
                var point = a + u * ab + v * ac;
                var f = Fields(point);
                if (f.LengthSquared() < .0001f)
                {
                    if (u < -.001f || v < -.001f || u + v > 1.001f ||
                        point.X * green.X <= 0 || point.Y * blue.Y < 0) break;
                    float score = Vector3.DistanceSquared(point, guide);
                    if (score < best) { best = score; result = point; }
                    break;
                }
                var du = (Fields(point + .01f * ab) - f) * 100;
                var dv = (Fields(point + .01f * ac) - f) * 100;
                float det = du.X * dv.Y - du.Y * dv.X;
                if (Math.Abs(det) < 1e-5f) break;
                u -= (f.X * dv.Y - f.Y * dv.X) / det;
                v -= (du.X * f.Y - du.Y * f.X) / det;
                if (u < -.5f || v < -.5f || u + v > 1.5f) break;
            }
        }
        var exact = result ?? LowConfidence?.Third(plan, green, blue, t, radiusFraction, rim);
        if (exact.HasValue || cloud is null) return exact;
        // Guide the wider search even when the traced arc itself has a gap. Put the
        // green-to-blue chord point on the requested shell in eye coordinates.
        var chord = Vector3.Lerp(green, blue, t);
        var shellGuide = chord * (target / Radius(chord));
        return cloud.AverageNearby(p =>
        {
            if (p.X * green.X <= 0 || p.Y * blue.Y < 0) return (float.PositiveInfinity, 0f);
            float dg = Vector3.Distance(p, green), db = Vector3.Distance(p, blue);
            if (Math.Abs(dg / (dg + db) - t) > 1f / 6) return (float.PositiveInfinity, 0f);
            float guideDistance = Vector3.DistanceSquared(p, shellGuide);
            float error = Fields(p).LengthSquared();
            return (Math.Max(error, guideDistance / 2.25f), error + guideDistance / 4);
        });
    }
}
