using System.Numerics;
using Xui.Apps.DemoApp.Pages.FaceModels;
using Xui.Apps.DemoApp.Pages.FaceScan;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>Geometric limits in the shared, tilted lens plane, in millimeters.</summary>
internal sealed class MaskLenses
{
    internal const int Rays = 48;
    internal const int DefaultGaze = 10, MaxGaze = 15;
    // Hundredths of the regularization weight. 20 / 150 preserves the
    // original bridge fit while allowing the full range up to brow stiffness.
    internal const int DefaultBridge = 20, FullStiffness = 150;
    internal int Gaze { get; }
    internal int Bridge { get; }
    internal const float HalfWidth = 65, HalfHeight = 30;
    internal const float EyeRadius = 11, Relief = 12, IgnoreRadius = EyeRadius + 8;
    private const float Depth = EyeRadius + Relief;
    internal const float Clearance = 1, NearLimit = 5;
    internal readonly record struct Contact(Vector3 Skin, float Gap)
    {
        // Use the same 0.02 mm stop tolerance as the clearance sweep.
        internal bool AtLimit => Gap <= Clearance + Tolerance;
    }
    private const float Tolerance = .02f;
    private readonly SurfaceProfile profile;
    internal readonly record struct Sample(Vector3? Skin, Vector3? Brow);
    internal sealed record Lens(Vector3 Center, Sample[] Samples, Vector3[] Outline, float[] Limits, float[] Visible, Contact?[] Contacts);
    internal const int Steps = Rays * 8;
    private const int Knots = 32;
    internal LensPlane Plane { get; }
    internal Lens[] Eyes { get; } = new Lens[2];

    internal MaskLenses(MaskContours plan, CancellationToken token, int gazeDegrees = DefaultGaze,
        int bridge = DefaultBridge, Action<float>? progress = null)
    {
        token.ThrowIfCancellationRequested();
        profile = plan.Profile;
        Gaze = gazeDegrees;
        Bridge = bridge;
        var (sin, cos) = MathF.SinCos(Gaze * MathF.PI / 180);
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
            const int checks = Rays + Steps;
            void Report(int completed) => progress?.Invoke((eye * checks + completed) / (2f * checks));
            int side = eye == 0 ? -1 : 1;
            float half = mesh.EyeHalfSpan;
            var center = new Vector3(side * half, 0, 0);
            var samples = new Sample[Rays];
            var visible = new float[Rays];
            var origin = Plane.Origin + center;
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
                float cap = Envelope(half, x, y);
                float r = cap;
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
                        r = Math.Min(r, hit);
                    }
                }
                var ray = Plane.Across * dir.X + Plane.Up * dir.Y;
                float clear = ClearRadius(plan.Profile, origin, ray, cap, 0);
                samples[i] = new(clear < cap ? origin + ray * clear : null, r < cap ? origin + ray * r : null);
                visible[i] = r;
                Report(i + 1);
            }

            var outward = side * Plane.Across;
            var limits = MeasureLimits(plan.Profile, origin, outward, Plane.Up, half, token,
                completed => Report(Rays + completed));
            var outline = FitOutline(origin, outward, Plane.Up, limits, visible, bridge);
            Eyes[eye] = new(origin, samples, outline, limits, visible, MeasureContacts(profile, outline, Plane.Normal, token));
        }
    }

    // A different bridge weight only changes the spline. Share the immutable
    // face and visibility measurements for this exact gaze angle.
    internal MaskLenses(MaskLenses source, int bridge, CancellationToken token)
    {
        profile = source.profile;
        Gaze = source.Gaze;
        Bridge = bridge;
        Plane = source.Plane;
        for (int eye = 0; eye < Eyes.Length; eye++)
        {
            var lens = source.Eyes[eye];
            var outward = eye == 0 ? -Plane.Across : Plane.Across;
            var outline = FitOutline(lens.Center, outward, Plane.Up, lens.Limits, lens.Visible, bridge);
            Eyes[eye] = lens with
            {
                Outline = outline,
                Contacts = MeasureContacts(profile, outline, Plane.Normal, token)
            };
        }
    }

    // Check the finished rim, not the sightline limits or the unconstrained rays.
    // Keep the triangle foot on the face even when the nearest spot is partway
    // through the 2 mm lens wall. A null sample breaks the trace.
    internal static Contact?[] MeasureContacts(SurfaceProfile face, Vector3[] rim, Vector3 normal, CancellationToken token)
    {
        var result = new Contact?[rim.Length];
        const float half = MaskOptics.Thickness / 2;
        for (int i = 0; i < rim.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var middle = rim[i] + half * normal;
            if (face.Closest(middle, NearLimit + half) is not { } skin) continue;
            float best = Vector3.Distance(middle, skin);
            // Quarter-mm sampling bounds the distance error near 1 mm to
            // sqrt(1 + .125²) - 1 < .008 mm. Include both end caps.
            for (int j = -4; j <= 4; j++)
            {
                if (j == 0) continue;
                var point = middle + (j * half / 4) * normal;
                if (face.Closest(point, Math.Min(best, NearLimit)) is not { } hit) continue;
                skin = hit;
                best = Vector3.Distance(point, hit);
            }
            if (best <= NearLimit) result[i] = new(skin, best);
        }
        return result;
    }

    internal static Vector3[] FitOutline(SurfaceProfile face, Vector3 origin, Vector3 outward, Vector3 up,
        float half, float[] visible, CancellationToken token) =>
        FitOutline(origin, outward, up, MeasureLimits(face, origin, outward, up, half, token), visible, DefaultBridge);

    private static float[] MeasureLimits(SurfaceProfile face, Vector3 origin, Vector3 outward, Vector3 up,
        float half, CancellationToken token, Action<int>? progress = null)
    {
        Vector3 Direction(float angle) => outward * MathF.Sin(angle) + up * MathF.Cos(angle);
        var limits = new float[Steps];
        var sectors = new float[Steps];
        for (int i = 0; i < Steps; i++)
        {
            float angle = i * MathF.Tau / Steps;
            limits[i] = Envelope(half, MathF.Sin(angle), MathF.Cos(angle));
        }
        // Certify the whole triangle fan, including the space between spokes.
        // At radius r, a point in the sector is within r * spread of its
        // bisector. Both edge vertices must fit this sector's safe radius.
        float spread = 2 * MathF.Sin(MathF.PI / (2 * Steps));
        for (int i = 0; i < Steps; i++)
        {
            token.ThrowIfCancellationRequested();
            var ray = Direction((i + .5f) * MathF.Tau / Steps);
            float cap = Math.Max(limits[i], limits[(i + 1) % Steps]);
            sectors[i] = ClearRadius(face, origin, ray, cap, spread);
            progress?.Invoke(i + 1);
        }
        for (int i = 0; i < Steps; i++)
            limits[i] = Math.Min(limits[i], Math.Min(sectors[(i + Steps - 1) % Steps], sectors[i]));
        return limits;
    }

    private static Vector3[] FitOutline(Vector3 origin, Vector3 outward, Vector3 up,
        float[] limits, float[] visible, int bridge)
    {
        Vector3 Direction(float angle) => outward * MathF.Sin(angle) + up * MathF.Cos(angle);
        var radii = Fit(limits, visible, bridge / 100f);
        var outline = new Vector3[radii.Length];
        for (int i = 0; i < radii.Length; i++)
            outline[i] = origin + Direction(i * MathF.Tau / Steps) * radii[i];
        return outline;
    }

    // Periodic cubic B-spline in polar coordinates. A single positive radius
    // per angle keeps the cut simple and makes each clearance bound linear.
    private static float[] Fit(float[] limits, float[] visible, float bridgeWeight)
    {
        if (limits.Min() <= 0) return [];
        const int stride = Steps / Knots;
        var knots = new float[Knots];
        var next = new float[Knots];
        var targets = new float[Knots];
        var stiffness = new float[Knots];
        var basis = new Vector4[stride];
        for (int j = 0; j < stride; j++)
        {
            float t = (float)j / stride, u = 1 - t;
            basis[j] = new Vector4(u * u * u, 4 - 6 * t * t + 3 * t * t * t, 4 - 6 * u * u + 3 * u * u * u, t * t * t) / 6;
        }
        for (int k = 0; k < Knots; k++)
        {
            float ray = (float)k * Rays / Knots;
            int i = (int)ray;
            float view = float.Lerp(visible[i], visible[(i + 1) % Rays], ray - i);
            float cap = limits[k * stride];
            // Above the bridge the nose can recede sharply. Let the lens
            // reclaim space there without following every visibility hit.
            // Fade back to the regular fit at gaze height and over the brow.
            var (x, y) = MathF.SinCos(k * MathF.Tau / Knots);
            float bridge = Math.Clamp(-x * 2 - .5f, 0, 1) * Math.Clamp(y * 4, 0, 1);
            stiffness[k] = float.Lerp(FullStiffness / 100f, bridgeWeight, bridge);
            float influence = float.Lerp(.72f, .16f, bridge);
            knots[k] = targets[k] = float.Lerp(cap, Math.Min(view, cap), influence) + .5f;
        }
        float At(int i) => knots[(i + Knots) % Knots];
        float Bend(int k) => stiffness[(k + Knots) % Knots] * (At(k - 1) - 2 * At(k) + At(k + 1));
        float Radius(int k, Vector4 weights) =>
            Vector4.Dot(weights, new(At(k - 1), At(k), At(k + 1), At(k + 2)));
        for (int pass = 0; pass < 64; pass++)
        {
            // Descend squared distance to targets plus squared second differences.
            for (int k = 0; k < Knots; k++)
            {
                float bend = Bend(k - 1) - 2 * Bend(k) + Bend(k + 1);
                next[k] = At(k) + .06f * (targets[k] - At(k) - bend);
            }
            (knots, next) = (next, knots);
            // Orthogonal projection onto each violated half-space. All basis
            // weights are nonnegative so corrections preserve earlier bounds.
            for (int n = 0; n < Steps; n++)
            {
                int i = pass % 2 == 0 ? n : Steps - 1 - n;
                int k = i / stride;
                var w = basis[i % stride];
                float excess = Radius(k, w) - limits[i];
                if (excess <= 0) continue;
                var correction = w * (excess / w.LengthSquared());
                for (int j = 0; j < 4; j++)
                    knots[(k + j + Knots - 1) % Knots] -= correction[j];
            }
        }
        var radii = new float[Steps];
        for (int i = 0; i < Steps; i++)
        {
            radii[i] = Radius(i / stride, basis[i % stride]);
            if (radii[i] <= 0) return [];
        }
        return radii;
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
    // step length. The required margin also grows by spread times that step.
    internal static float ClearRadius(SurfaceProfile face, Vector3 origin, Vector3 ray, float cap, float spread)
    {
        float r = 0;
        while (r < cap)
        {
            var point = origin + r * ray;
            float gap = face.Closest(point, 4) is { } hit ? Vector3.Distance(point, hit) : 4;
            float free = gap - Clearance - spread * r;
            if (free <= Tolerance) break;
            r = Math.Min(cap, r + free / (1 + spread));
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
