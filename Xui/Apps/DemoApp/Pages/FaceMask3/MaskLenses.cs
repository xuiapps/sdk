using System.Numerics;
using Xui.Apps.DemoApp.Pages.FaceModels;
using Xui.Apps.DemoApp.Pages.FaceScan;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>Geometric limits in the shared, tilted lens plane, in millimeters.</summary>
internal sealed class MaskLenses
{
    internal const int Rays = 48;
    internal const int DefaultGaze = 10;
    internal readonly record struct Stiffness(int Nose, int Brow)
    {
        internal static readonly Stiffness Default = new(15, 200);

        // Angles are measured in each lens plane from up toward the temple.
        internal float Weight(float outward, float aboveDip, float angle, float? dipAngle)
        {
            float lower = float.Lerp(100, Nose, Smooth(-outward / 15));
            float upper = float.Lerp(Brow, 100, Smooth((outward - 8) / 16));
            float regular = .015f * float.Lerp(lower, upper, Smooth((aboveDip - 4) / 6));
            if (dipAngle is not { } direction) return regular;
            float distance = Math.Abs(MathF.IEEERemainder(angle - direction, MathF.Tau));
            const float span = MathF.PI / 12;
            return regular * Smooth((distance - span) / span);
        }
    }

    internal int Gaze { get; }
    internal Stiffness Weights { get; }
    private static float Smooth(float t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }

    internal const float HalfWidth = 65, HalfHeight = 30;
    internal const float EyeRadius = LidPatch.EyeRadius, Relief = 12;
    private const float Depth = EyeRadius + Relief;
    internal const float Clearance = 1, NearLimit = 5;
    internal readonly record struct Contact(Vector3 Skin, float Gap)
    {
        // Use the same 0.02 mm stop tolerance as the clearance sweep.
        internal bool AtLimit => Gap <= Clearance + Tolerance;
    }
    private const float Tolerance = .02f;
    private readonly SurfaceProfile profile;
    private readonly Lazy<LensClearance> diagnostics;
    internal sealed record Bounds(float[] Hard, Vector3?[] Hits, Vector2? Dip, float HalfIpd,
        LensProbe.Fan? Brow = null, BrowContour? Contour = null, BrowTurn? Turn = null)
    {
        private float[]? fit;
        internal float[] Fit => fit ??= BrowLimits(Hard, Dip, HalfIpd, Brow, Turn);
    }
    internal sealed record Lens(Vector3 Center, Bounds Limits, Vector3[] Outline, LensProbe? Probe,
        Lazy<Contact?[]> WallContacts, Lazy<MaskContours.Segment[][]> OffsetSections)
    {
        internal Contact?[] Contacts => WallContacts.Value;
        internal MaskContours.Segment[][] Sections => OffsetSections.Value;
    }
    internal const int Steps = Rays * 8;
    private const int Knots = Rays;
    internal LensPlane Plane { get; }
    internal MaskContours.Segment[][] FaceClearance { get; }
    internal Lens[] Eyes { get; } = new Lens[2];

    internal MaskLenses(MaskContours plan, CancellationToken token, int gazeDegrees = DefaultGaze,
        Stiffness? weights = null, Action<float>? progress = null)
    {
        token.ThrowIfCancellationRequested();
        profile = plan.Profile;
        Gaze = gazeDegrees;
        Weights = weights ?? Stiffness.Default;
        var (sin, cos) = MathF.SinCos(Gaze * MathF.PI / 180);
        var gaze = new Vector3(0, -sin, cos);
        Plane = new(plan.Surface.EyeMidDepth * Vector3.UnitZ + Depth * gaze, Vector3.UnitX, new(0, cos, sin), gaze);
        // The fit uses a 4 mm search and a 2.5 mm brow target. Reserve the
        // larger grid for the optional 3, 6, 9 and 12 mm diagnostic lines.
        var clearance = new LensClearance(plan.Surface, Plane, token, reach: 5);
        diagnostics = new(() => new(plan.Surface, Plane, token));
        FaceClearance = LensClearance.OnFace(plan.Surface, Plane, token);
        var bounds = new Bounds[2];
        var probes = new LensProbe?[2];
        for (int eye = 0; eye < 2; eye++)
        {
            int side = eye == 0 ? -1 : 1;
            var outward = side * Plane.Across;
            float half = plan.Surface.EyeHalfSpan;
            var origin = Plane.Origin + half * outward;
            probes[eye] = LensProbe.Roll(plan.Surface, Plane, origin, plan.NoseDip, token);
            bounds[eye] = MeasureLimits(profile, origin, outward, Plane.Up, half, plan.NoseDip, token,
                completed => progress?.Invoke((eye * 2 * Steps + completed) / (4f * Steps)), Plane, probes[eye],
                BrowContour.Find(FaceClearance, Plane, origin, outward, half), clearance);
        }
        MatchBrows(bounds, (eye, x) => clearance.BrowHeight(Plane.Origin +
            (eye == 0 ? -1 : 1) * (bounds[eye].HalfIpd + x) * Plane.Across));
        FitPair(bounds, probes, token);
    }

    private void FitPair(Bounds[] bounds, LensProbe?[] probes, CancellationToken token)
    {
        var radii = Fit(bounds, Weights);
        for (int eye = 0; eye < 2; eye++)
        {
            var outward = eye == 0 ? -Plane.Across : Plane.Across;
            var center = Plane.Origin + bounds[eye].HalfIpd * outward;
            var outline = Outline(center, outward, Plane.Up, radii[eye]);
            // These overlays are only requested by the diagnostic viewer.
            Eyes[eye] = new(center, bounds[eye], outline, probes[eye],
                new(() => MeasureContacts(profile, outline, Plane.Normal, token)),
                new(() => diagnostics.Value.Trace(center, outline, token)));
        }
    }

    // Offline comparisons reuse the measured limits for this gaze.
    internal MaskLenses(MaskLenses source, Stiffness weights, CancellationToken token)
    {
        profile = source.profile;
        diagnostics = source.diagnostics;
        Gaze = source.Gaze;
        Weights = weights;
        Plane = source.Plane;
        FaceClearance = source.FaceClearance;
        FitPair([source.Eyes[0].Limits, source.Eyes[1].Limits],
            [source.Eyes[0].Probe, source.Eyes[1].Probe], token);
    }

    // Measure the finished rim after fitting the spline.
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

    internal static Bounds MeasureLimits(SurfaceProfile face, Vector3 origin, Vector3 outward, Vector3 up,
        float half, Vector3? dip, CancellationToken token, Action<int>? progress = null,
        LensPlane? plane = null, LensProbe? probe = null, BrowContour? contour = null, LensClearance? grid = null)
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
            sectors[i] = ClearRadius(face, origin, ray, cap, spread, grid);
            progress?.Invoke(i + 1);
        }
        var hits = new Vector3?[Steps];
        for (int i = 0; i < Steps; i++)
        {
            token.ThrowIfCancellationRequested();
            float cap = limits[i];
            limits[i] = Math.Min(cap, Math.Min(sectors[(i + Steps - 1) % Steps], sectors[i]));
            // A sector that cleared the full envelope needs no second sweep.
            // Only mark a direct hit after checking without the sector margin.
            if (limits[i] < cap)
            {
                var ray = Direction(i * MathF.Tau / Steps);
                float r = ClearRadius(face, origin, ray, cap, 0, grid);
                if (r < cap) hits[i] = origin + r * ray;
            }
            progress?.Invoke(Steps + i + 1);
        }
        Vector2? projected = dip is { } p
            ? new Vector2(Vector3.Dot(p - origin, outward), Vector3.Dot(p - origin, up)) : null;
        LensProbe.Fan? brow = null;
        if (plane is { } lens && dip is { } root)
        {
            // The rolling probe can be absent or reach the dip without touching
            // skin. In that case start at the nearest direct hit on this lens.
            Vector3? seed = probe is { Contacts.Length: > 0 }
                ? probe.Contacts.MaxBy(hit => Vector3.Dot(hit, up))
                : hits.Where(hit => hit.HasValue).MinBy(hit => Vector3.DistanceSquared(hit!.Value, root));
            if (seed is { } point)
                brow = LensProbe.Sweep(face, lens, origin, outward, half, point, token);
        }
        return new(limits, hits, projected, half, brow, contour);
    }

    internal readonly record struct BrowTurn(Vector2 Wall, float Radius, Vector2 Join)
    {
        // First knot at or above the shared horizontal tangent.
        internal int FirstShared => Knots + (int)MathF.Ceiling(MathF.Atan2(Join.X, Join.Y) * Knots / MathF.Tau);
    }

    // Keep the 1 mm wall independent until it turns into a common brow.
    // The deeper contour supplies a height estimate, never a row of knots.
    internal static void MatchBrows(Bounds[] eyes, Func<int, float, float?> heightAt)
    {
        const int nasal = 3 * Steps / 4;
        if (eyes.Any(b => b.Dip is not { X: < 0, Y: > 0 and < HalfHeight } ||
            b.Hard[nasal] < 10 || b.HalfIpd >= HalfWidth)) return;
        if (eyes.All(b => b.Hard[nasal] >= b.HalfIpd && b.Contour is null)) return;

        float Height(int eye)
        {
            var b = eyes[eye];
            if (heightAt(eye, 6 - b.Hard[nasal]) is { } measured) return measured;
            if (b.Contour is { Points: var arc }) return arc[^2].Y;
            if (b.Brow is { Used: >= 4, Join.Y: > 0 and < HalfHeight } fan) return fan.Join.Y;
            return b.Dip!.Value.Y;
        }

        // Split small discrepancies, but move at most half a millimeter
        // above the lower of the two measured 2.5 mm clearance targets.
        float a = Height(0), b = Height(1);
        float height = Math.Clamp(Math.Min((a + b) / 2, Math.Min(a, b) + .5f), 5, HalfHeight - 2);
        float radius = Math.Min(5, height * .48f);
        Vector2 Wall(Bounds lens)
        {
            float y = height - radius;
            float x = -lens.Hard[nasal];
            // Track the actual nose until the turn. If the measured wall
            // runs out, limit how far it can flare into the empty bridge.
            for (int i = 1; i < Steps / 4; i++)
            {
                var (sin, cos) = MathF.SinCos(i * MathF.Tau / Steps);
                float r = lens.Hard[nasal + i];
                if (r * sin >= y) return new(Math.Clamp(-r * cos, x - .55f * y, x + 1), y);
            }
            return new(x, y);
        }

        var left = Wall(eyes[0]);
        var right = Wall(eyes[1]);
        var join = new Vector2(Math.Max(left.X, right.X) + radius, height);
        for (int eye = 0; eye < 2; eye++)
        {
            var limits = eyes[eye];
            eyes[eye] = new(limits.Hard, limits.Hits, limits.Dip, limits.HalfIpd, limits.Brow,
                limits.Contour, new(eye == 0 ? left : right, radius, join));
        }
    }

    // Coordinates in each lens plane are relative to the gaze center,
    // positive toward the temple. Keep direct hits independent of the guide.
    private static float[] BrowLimits(float[] hard, Vector2? projected, float halfIpd, LensProbe.Fan? brow, BrowTurn? turn)
    {
        float width = HalfWidth - halfIpd;
        if (projected is not { X: < 0, Y: > 0 and < HalfHeight } dip || width <= 0)
            return hard;

        var limits = (float[])hard.Clone();
        // Leave the bottom half alone and rejoin the exact superellipse
        // with its analytic tangent at 45% of the temporal half-width.
        const float u = .45f;
        float v = MathF.Sqrt(MathF.Sqrt(1 - u * u * u * u));
        var shoulder = new Vector2(width * u, HalfHeight * v);
        var handle = new Vector2(0, HalfHeight / (v * v * v));
        if (turn is { } corner)
        {
            var (wall, radius, join) = corner;
            var nose = new Vector2(-hard[3 * Steps / 4], 0);
            var end = wall + new Vector2(radius, radius);
            // Follow the independent nasal limit up to the fillet. The
            // quarter circle has vertical and horizontal end tangents.
            Clip(nose, Vector2.Lerp(nose, wall, 1f / 3), wall - wall.Y / 3 * Vector2.UnitY,
                wall, extendToNose: false);
            float reach = .55228475f * radius;
            Clip(wall, wall + reach * Vector2.UnitY, end - reach * Vector2.UnitX, end, extendToNose: false);
            if (end.X < join.X) Clip(end, end, join, join, extendToNose: false);
            // One S-curve to the squircle. No intermediate samples of the
            // brow are used as controls along this broad, shared sweep.
            Clip(join, join + .36f * (shoulder.X - join.X) * Vector2.UnitX, handle, shoulder, extendToNose: false);
        }
        else if (brow is { Used: >= 4, Anchor: { X: < 0, Y: > 0 and < HalfHeight - 1 } })
        {
            // The broad contact run controls the tangent even when finer
            // measurements have moved the join closer to the brow.
            var start = brow.Join;
            var crest = new Vector2(.45f * width, float.Lerp(start.Y, HalfHeight, .8f));
            float span = crest.X - start.X;
            float run = .4f * span;
            if (brow.Slope > 0) run = Math.Min(run, (crest.Y - start.Y) / brow.Slope);
            if (brow.Slope < 0) run = Math.Min(run, -.5f * start.Y / brow.Slope);

            // Turn from the measured nose wall into the same fitted line
            // that leaves the anchor. Estimate the wall tangent over 7.5°.
            const int nasal = 3 * Steps / 4, stride = Steps / Rays;
            var nose = new Vector2(-hard[nasal], 0);
            var (sin, cos) = MathF.SinCos(MathF.Tau / Rays);
            var below = -hard[nasal - stride] * new Vector2(cos, sin);
            float lean = Math.Clamp((nose.X - below.X) / Math.Max(.01f, -below.Y), -.75f, 0);
            var tangent = new Vector2(1, brow.Slope);
            // The projected brow can already be inboard of the nose wall.
            // Avoid pulling it deeper into the nose. Keep one angular sample
            // of tangent there and open up the handle as room increases.
            float sample = start.Length() * MathF.Tau / Steps;
            float reach = Math.Min(.5f * start.Y, Math.Max(sample, .5f * (start.X - nose.X)));
            Clip(nose, nose + .25f * start.Y * new Vector2(lean, 1),
                start - reach * Vector2.Normalize(tangent), start, extendToNose: false);
            Clip(start, start + run * tangent,
                crest - .34f * span * Vector2.UnitX, crest, extendToNose: false);

            // Round the shoulder from a horizontal tangent to the vertical
            // tangent at the temple. The lower half retains its full envelope.
            var side = new Vector2(width, 0);
            Clip(crest, crest + .75f * (width - crest.X) * Vector2.UnitX,
                new(width, .75f * crest.Y), side, extendToNose: false);
        }
        else
        {
            // Sparse brow. Start horizontally at the red dip and meet the
            // fourth-power squircle at its original tangent.
            Clip(dip, new(0, dip.Y), handle, shoulder, extendToNose: true);
        }

        void Clip(Vector2 start, Vector2 first, Vector2 second, Vector2 end, bool extendToNose)
        {
            Vector2 Point(float t)
            {
                float s = 1 - t;
                return s * s * s * start + 3 * s * s * t * first + 3 * s * t * t * second + t * t * t * end;
            }

            // Intersect each upper spoke with the guide before spline fitting.
            for (int i = 0; i < Steps; i++)
            {
                var (x, y) = MathF.SinCos(i * MathF.Tau / Steps);
                if (y <= 0 || x * end.Y >= y * end.X) continue;
                if (x * start.Y < y * start.X)
                {
                    if (extendToNose) limits[i] = Math.Min(limits[i], start.Y / y);
                    continue;
                }
                float lo = 0, hi = 1;
                for (int j = 0; j < 20; j++)
                {
                    float t = (lo + hi) / 2;
                    var p = Point(t);
                    if (p.X * y < p.Y * x) lo = t;
                    else hi = t;
                }
                limits[i] = Math.Min(limits[i], Point((lo + hi) / 2).Length());
            }
        }
        return limits;
    }

    internal static Vector3[] FitOutline(Vector3 origin, Vector3 outward, Vector3 up,
        Bounds bounds, Stiffness weights) => Outline(origin, outward, up, Fit([bounds], weights)[0]);

    private static Vector3[] Outline(Vector3 origin, Vector3 outward, Vector3 up, float[] radii)
    {
        Vector3 Direction(float angle) => outward * MathF.Sin(angle) + up * MathF.Cos(angle);
        var outline = new Vector3[radii.Length];
        for (int i = 0; i < radii.Length; i++)
            outline[i] = origin + Direction(i * MathF.Tau / Steps) * radii[i];
        return outline;
    }

    // Periodic cubic B-spline in polar coordinates. A single positive radius
    // per angle keeps the cut simple and makes each clearance bound linear.
    internal static float[][] Fit(Bounds[] eyes, Stiffness weights)
    {
        // Share the brow from the horizontal join. Include one extra
        // control on either side for the support of the cubic basis.
        var splines = eyes.Select(b => new Spline(b, weights)).ToArray();
        bool pair = splines.Length == 2 && splines.All(s => !s.Blocked);
        int first = eyes[0].Turn?.FirstShared ?? 3 * Knots / 4;
        void Share(bool projected)
        {
            if (!pair) return;
            var a = splines[0].Controls;
            var b = splines[1].Controls;
            for (int k = 0; k < Knots; k++)
            {
                if (k > Knots / 4 + 1 && k < first - 1) continue;
                a[k] = b[k] = projected ? Math.Min(a[k], b[k]) : .5f * (a[k] + b[k]);
            }
        }

        for (int pass = 0; pass < 384; pass++)
        {
            foreach (var s in splines) s.Relax();
            Share(false);
            foreach (var s in splines) s.Project(pass);
            // Basis weights are nonnegative. Taking the tighter correction
            // cannot violate either scan's clearance, even at the joins.
            Share(true);
        }
        return splines.Select(s => s.Sample()).ToArray();
    }

    private sealed class Spline
    {
        private const int Stride = Steps / Knots;
        private readonly float[] limits;
        private readonly float[] targets = new float[Knots], stiffness = new float[Knots];
        private readonly Vector4[] basis = new Vector4[Stride];
        private float[] next = new float[Knots];
        internal float[] Controls { get; private set; } = new float[Knots];
        internal bool Blocked { get; }

        internal Spline(Bounds bounds, Stiffness weights)
        {
            limits = bounds.Fit;
            Blocked = limits.Min() <= 0;
            float? dipAngle = bounds.Dip is { } dip ? MathF.Atan2(dip.X, dip.Y) : null;
            for (int j = 0; j < Stride; j++)
            {
                float t = (float)j / Stride, u = 1 - t;
                basis[j] = new Vector4(u * u * u, 4 - 6 * t * t + 3 * t * t * t, 4 - 6 * u * u + 3 * u * u * u, t * t * t) / 6;
            }
            // Preserve the second-derivative penalty calibrated on 32 knots.
            const float density = Knots / 32f;
            const float bendScale = density * density * density;
            for (int k = 0; k < Knots; k++)
            {
                float cap = limits[k * Stride];
                float angle = k * MathF.Tau / Knots;
                var (x, y) = MathF.SinCos(angle);
                float penalty = weights.Weight(x * cap, y * cap - (bounds.Dip?.Y ?? 0), angle, dipAngle);
                // The old dip exemption can cover the entire fillet. Ease in
                // a light brow penalty over the last part of the turn
                // so the shared sweep cannot push a kink into the join.
                if (bounds.Turn is { } turn && x < 0 && y > 0)
                {
                    float blend = Smooth((k - turn.FirstShared + 3) / 3f);
                    penalty = Math.Max(penalty, .0015f * weights.Brow * blend);
                }
                stiffness[k] = bendScale * penalty;
                Controls[k] = targets[k] = cap + .5f;
            }
        }

        private float At(int i) => Controls[(i + Knots) % Knots];
        private float Bend(int k) => stiffness[(k + Knots) % Knots] * (At(k - 1) - 2 * At(k) + At(k + 1));
        private float Radius(int k, Vector4 weights) =>
            Vector4.Dot(weights, new(At(k - 1), At(k), At(k + 1), At(k + 2)));

        internal void Relax()
        {
            if (Blocked) return;
            // At 200% stiffness the step must stay below 2 / (1 + 16 * 3 * bendScale).
            for (int k = 0; k < Knots; k++)
            {
                float bend = Bend(k - 1) - 2 * Bend(k) + Bend(k + 1);
                next[k] = At(k) + .01f * (targets[k] - At(k) - bend);
            }
            (Controls, next) = (next, Controls);
        }

        internal void Project(int pass)
        {
            if (Blocked) return;
            for (int n = 0; n < Steps; n++)
            {
                int i = pass % 2 == 0 ? n : Steps - 1 - n;
                int k = i / Stride;
                var w = basis[i % Stride];
                float excess = Radius(k, w) - limits[i];
                if (excess <= 0) continue;
                var correction = w * (excess / w.LengthSquared());
                for (int j = 0; j < 4; j++)
                    Controls[(k + j + Knots - 1) % Knots] -= correction[j];
            }
        }

        internal float[] Sample()
        {
            if (Blocked) return [];
            var radii = new float[Steps];
            for (int i = 0; i < Steps; i++)
                radii[i] = Radius(i / Stride, basis[i % Stride]);
            return radii.Min() > 0 ? radii : [];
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
    // step length. The required margin also grows by spread times that step.
    internal static float ClearRadius(SurfaceProfile face, Vector3 origin, Vector3 ray, float cap, float spread,
        LensClearance? grid = null)
    {
        float r = 0;
        while (r < cap)
        {
            var point = origin + r * ray;
            float gap = grid?.ClearsSearch(point, 4) != true && face.Closest(point, 4) is { } hit
                ? Vector3.Distance(point, hit) : 4;
            float free = gap - Clearance - spread * r;
            if (free <= Tolerance) break;
            r = Math.Min(cap, r + free / (1 + spread));
        }
        return r;
    }
}
