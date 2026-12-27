using System.Numerics;
using Xui.Apps.DemoApp.Pages.FaceModels;
using static Xui.Apps.DemoApp.Pages.FaceMask3.MaskLenses;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>Optional finishing pass on the two completed, equally spaced polar rims.</summary>
internal sealed class LensRefinement
{
    private const float Travel = 3, BrowGap = 2;
    private readonly MaskLenses source;
    private readonly SurfaceProfile face;
    private readonly Lazy<LensClearance> diagnostics;
    private readonly Vector3[][] shifts;
    internal bool Available => shifts.Length == 2;

    internal LensRefinement(MaskContours plan, MaskLenses source, CancellationToken token)
    {
        this.source = source;
        face = plan.Profile;
        diagnostics = new(() => new(plan.Surface, source.Plane, token));
        shifts = Calculate(source.Eyes, source.Plane.Up, face, token);
    }

    // Only the displacements are blended during a drag. Preserve the measured
    // pair verbatim at zero, including the original diagnostic overlays.
    internal Lens[] At(int percent)
    {
        if (!Available || percent <= 0) return source.Eyes;
        float t = Math.Min(1, percent / 100f);
        var pair = new Lens[2];
        for (int eye = 0; eye < 2; eye++)
        {
            var lens = source.Eyes[eye];
            var rim = new Vector3[Steps];
            for (int i = 0; i < Steps; i++) rim[i] = lens.Outline[i] + t * shifts[eye][i];
            pair[eye] = lens with
            {
                Outline = rim,
                WallContacts = new(() => MeasureContacts(face, rim, source.Plane.Normal, default)),
                OffsetSections = new(() => diagnostics.Value.Trace(lens.Center, rim, default))
            };
        }
        return pair;
    }

    private static float Ease(float value)
    {
        float t = Math.Clamp(value, 0, 1);
        return t * t * (3 - 2 * t);
    }

    // Work in identical, outward-positive coordinates for both eyes. Each
    // edit moves one cubic B-spline control. At the ends of its support
    // displacement, slope and curvature all return to zero.
    private const int Nose = 3 * Steps / 4, Stride = 4;
    private const int CheekStart = 108, CheekEnd = 240, Shoulder = Steps + 28;
    private sealed class Rim(Lens lens)
    {
        internal readonly float[] Original = lens.Outline.Select(p => Vector3.Distance(p, lens.Center)).ToArray();
        internal readonly float[] Move = new float[Steps], Min = new float[Steps], Max = new float[Steps];
        internal readonly float[] Lift = new float[Steps], Match = new float[Steps];
        internal readonly Vector2[] Points = new Vector2[Steps];

        internal void Update(int i) => Points[i] = Directions[i] * (Original[i] + Move[i]);
    }

    private static readonly Vector2[] Directions = Enumerable.Range(0, Steps).Select(i =>
    {
        var (x, y) = MathF.SinCos(i * MathF.Tau / Steps);
        return new Vector2(x, y);
    }).ToArray();

    internal static Vector3[][] Calculate(Lens[] pair, Vector3 up, SurfaceProfile face, CancellationToken token)
    {
        if (pair.Length != 2 || pair.Any(lens => lens.Outline.Length != Steps)) return [];
        Rim[] rims = [new(pair[0]), new(pair[1])];
        var brows = new List<Control>();
        var cheeks = new List<Control>();
        for (int eye = 0; eye < 2; eye++)
        {
            var lens = pair[eye];
            var rim = rims[eye];
            for (int i = 0; i < Steps; i++) rim.Update(i);
            int start = BrowLimits(lens, rim, up, face, token);
            // The broad shoulder and the temple are left on the original
            // squircle. The shorter the free sweep, the fewer controls.
            AddControls(brows, rim, start, Shoulder, 12);
            for (int i = CheekStart; i <= CheekEnd; i++)
            {
                float lateral = lens.Limits.HalfIpd + rim.Points[i].X;
                float bottom = Ease((-rim.Points[i].Y - 20) / 6);
                rim.Min[i] = -Travel * Ease((lateral - 12 + 6 * bottom) / 6);
                rim.Match[i] = Ease((lateral - 12) / 10);
            }
            // Move the long arc as a unit first, then refine its transitions.
            AddControls(cheeks, rim, CheekStart, CheekEnd, 22);
            AddControls(cheeks, rim, CheekStart, CheekEnd, 8);
        }
        Fair(rims, brows, Nose, Shoulder, false, token);
        if (Enumerable.Range(CheekStart, CheekEnd - CheekStart).Any(i =>
            Math.Abs(rims[0].Original[i] - rims[1].Original[i]) > .05f))
            Fair(rims, cheeks, CheekStart, CheekEnd, true, token);
        Vector3[][] shifts = [new Vector3[Steps], new Vector3[Steps]];
        for (int eye = 0; eye < 2; eye++)
            for (int i = 0; i < Steps; i++)
                shifts[eye][i] = (pair[eye].Outline[i] - pair[eye].Center) *
                    (rims[eye].Move[i] / rims[eye].Original[i]);
        return shifts;
    }

    private static int BrowLimits(Lens lens, Rim rim, Vector3 up, SurfaceProfile face, CancellationToken token)
    {
        float height = lens.Limits.Turn is { } turn ? turn.Wall.Y + .6f * turn.Radius
            : Math.Max(4, (lens.Limits.Dip?.Y ?? 10) * .75f);
        int start = Nose;
        while (start < Steps && Vector3.Dot(lens.Outline[start] - lens.Center, up) < height) start++;
        if (start >= Steps - 1) return Shoulder;

        // Start after the last inner brow contact. Only a clear brow gets
        // a straightening target, and that chord is a preference, never a cut.
        int lastHit = start;
        for (int i = start + 1; i < Steps; i++)
            if (lens.Limits.Hits[i] is { } hit &&
                Directions[i].X * Vector3.Distance(hit, lens.Center) >= 6 - lens.Limits.Hard[Nose])
                lastHit = i;

        var r = rim.Original;
        float slope = (rim.Points[start].Y - r[0]) / rim.Points[start].X;
        float previous = SectorLimit(face, lens, r, lastHit);
        for (int k = lastHit + 1; k < Shoulder; k++)
        {
            token.ThrowIfCancellationRequested();
            int i = k % Steps;
            float next = SectorLimit(face, lens, r, i);
            float free = Math.Clamp(Math.Min(previous, next) - r[i], 0, Travel);
            previous = next;
            rim.Max[i] = Math.Clamp(lens.Limits.Hard[i] - r[i], 0, free);
            float lateral = lens.Limits.HalfIpd + rim.Points[i].X;
            rim.Match[i] = Ease((lateral - 12) / 12) * Ease(free / 1.5f);
            // Preserve the high point. Do not lower it to match a lower arch.
            rim.Min[i] = -1.5f * rim.Match[i] * Ease(-rim.Points[i].X / 10);
            if (lastHit == start && k < Steps)
            {
                float chord = r[0] / (Directions[i].Y - slope * Directions[i].X);
                rim.Lift[i] = Math.Clamp(chord - r[i], 0, rim.Max[i]);
            }
        }
        return lastHit;
    }

    private readonly record struct Control(Rim Rim, int Start, float[] Basis);

    private static void AddControls(List<Control> controls, Rim rim, int start, int end, int spacing)
    {
        int spans = (end - start) / spacing;
        if (spans < 4) return;
        float width = (end - start) / (float)spans;
        for (int j = 0; j <= spans - 4; j++)
        {
            int first = start + j * (end - start) / spans;
            int last = start + ((j + 4) * (end - start) + spans - 1) / spans;
            var basis = new float[last - first + 1];
            for (int i = 1; i < basis.Length - 1; i++)
            {
                float t = Math.Abs((first + i - start) / width - j - 2);
                basis[i] = t < 1 ? (4 - 6 * t * t + 3 * t * t * t) / 6 : (2 - t) * (2 - t) * (2 - t) / 6;
            }
            controls.Add(new(rim, first, basis));
        }
    }

    // Coordinate descent in the small control net. Intersect the interval
    // for the whole basis function with all the per-ray bounds. Clipping a
    // sampled outline after the solve would put the kinks back.
    private static void Fair(Rim[] rims, List<Control> controls, int start, int end, bool cheek, CancellationToken token)
    {
        if (controls.Count == 0) return;
        var saved = new float[Steps];
        float best = Energy(rims, start, end, cheek);
        for (float step = 2; step >= .015625f; step *= .5f)
        for (int pass = 0; pass < 6; pass++)
        {
            token.ThrowIfCancellationRequested();
            bool improved = false;
            for (int c = 0; c < controls.Count; c++)
            {
                var (rim, offset, basis) = controls[pass % 2 == 0 ? c : controls.Count - c - 1];
                float lo = -step, hi = step;
                for (int j = 1; j < basis.Length - 1; j++)
                {
                    int i = (offset + j) % Steps;
                    saved[j] = rim.Move[i];
                    lo = Math.Max(lo, (rim.Min[i] - rim.Move[i]) / basis[j]);
                    hi = Math.Min(hi, (rim.Max[i] - rim.Move[i]) / basis[j]);
                }
                float accepted = 0, trial = 0;
                void Move(float value)
                {
                    for (int j = 1; j < basis.Length - 1; j++)
                    {
                        int i = (offset + j) % Steps;
                        // Use the same starting values for both trials and
                        // round any floating-point overshoot back in bounds.
                        rim.Move[i] = Math.Clamp(saved[j] + value * basis[j], rim.Min[i], rim.Max[i]);
                        rim.Update(i);
                    }
                    trial = value;
                }
                void Try(float value)
                {
                    Move(value);
                    float cost = Energy(rims, start, end, cheek);
                    if (cost >= best) return;
                    accepted = value;
                    best = cost;
                    improved = true;
                }
                if (lo < -.0001f) Try(lo);
                if (hi > .0001f) Try(hi);
                if (trial != accepted) Move(accepted);
            }
            if (!improved) break;
        }
    }

    private static float Square(float x) => x * x;

    // Same circumcircle in head coordinates. The tooth points outward
    // on convex arcs and inward on concave ones. Cap the display at 10 mm.
    internal static Vector3 CombTip(Vector3[] edge, int i)
    {
        var u = edge[i] - edge[(i + Steps - Stride) % Steps];
        var v = edge[(i + Stride) % Steps] - edge[i];
        var chord = u + v;
        var normal = Vector3.Cross(chord, Vector3.Cross(u, v));
        float scale = MathF.Sqrt(u.LengthSquared() * v.LengthSquared()) * chord.LengthSquared();
        return edge[i] + normal * (150 / Math.Max(.00001f, Math.Max(scale, 15 * normal.Length())));
    }

    // Signed curvature from the circumcircle through three samples.
    // Positive is convex in the outward-positive clockwise lens plane.
    private static float Curvature(Rim rim, int k)
    {
        var a = rim.Points[(k - Stride) % Steps];
        var b = rim.Points[k % Steps];
        var c = rim.Points[(k + Stride) % Steps];
        var u = b - a;
        var v = c - b;
        float denominator = MathF.Sqrt(u.LengthSquared() * v.LengthSquared() * (c - a).LengthSquared());
        return 2 * (u.Y * v.X - u.X * v.Y) / Math.Max(denominator, .00001f);
    }

    private static float Energy(Rim[] rims, int start, int end, bool cheek)
    {
        var a = rims[0];
        var b = rims[1];
        float cost = 0, ka = Curvature(a, start - Stride), kb = Curvature(b, start - Stride);
        for (int k = start; k <= end + Stride; k += Stride)
        {
            int i = k % Steps;
            float nextA = Curvature(a, k), nextB = Curvature(b, k);
            float da = Vector2.Distance(a.Points[i], a.Points[(k - Stride) % Steps]);
            float db = Vector2.Distance(b.Points[i], b.Points[(k - Stride) % Steps]);
            float match = Math.Min(a.Match[i], b.Match[i]);
            // Approximate the integral of squared curvature variation.
            cost += 40000 * (Square(nextA - ka) / Math.Max(.1f, da) + Square(nextB - kb) / Math.Max(.1f, db));
            ka = nextA;
            kb = nextB;
            float loss = cheek ? 1 : 2 + 3 * (1 - match);
            cost += loss * (MovementCost(a, i) + MovementCost(b, i));
            cost += match * ((cheek ? 20 : 10) * Vector2.DistanceSquared(a.Points[i], b.Points[i]) + 1600 * Square(ka - kb));
            if (cheek)
                cost += 200000 * (Square(Math.Min(0, ka)) + Square(Math.Min(0, kb)));
            else
                cost += 7 * (Square(a.Move[i] - a.Lift[i]) + Square(b.Move[i] - b.Lift[i]));
        }
        return cost;
    }

    // d atan(radius / relief) / d radius, relative to a 30 mm aperture.
    // A millimeter removed at a short radius costs more angular aperture.
    private static float MovementCost(Rim rim, int i)
    {
        float weight = rim.Move[i] < 0
            ? (Square(Relief) + Square(HalfHeight)) / (Square(Relief) + Square(rim.Original[i]))
            : 1;
        return weight * Square(rim.Move[i]);
    }

    // Any newly covered area starts beyond the old edge's minimum
    // projection onto the bisector. Reserve the full half-sector width
    // when marching out from there. Hard[] still protects the whole fan.
    private static float SectorLimit(SurfaceProfile face, Lens lens, float[] radii, int i)
    {
        int j = (i + 1) % Steps;
        var ray = Vector3.Normalize((lens.Outline[i] - lens.Center) / radii[i] +
            (lens.Outline[j] - lens.Center) / radii[j]);
        float radius = Math.Min(radii[i], radii[j]) * MathF.Cos(MathF.PI / Steps);
        float cap = Math.Max(radii[i], radii[j]) + Travel;
        float margin = BrowGap + cap * 2 * MathF.Sin(MathF.PI / (2 * Steps));
        while (radius < cap)
        {
            var p = lens.Center + radius * ray;
            if (face.Closest(p, margin + cap - radius) is not { } hit) return cap;
            float gap = Vector3.Distance(hit, p) - margin;
            if (gap < .01f) break;
            radius = Math.Min(cap, radius + gap);
        }
        return radius;
    }
}
