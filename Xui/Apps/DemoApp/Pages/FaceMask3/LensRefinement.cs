using System.Numerics;
using Xui.Apps.DemoApp.Pages.FaceModels;
using static Xui.Apps.DemoApp.Pages.FaceMask3.MaskLenses;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>Optional finishing pass on the two completed, equally spaced polar rims.</summary>
internal sealed class LensRefinement
{
    private const float Extension = 3, BrowGap = 2;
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
        shifts = Calculate(source.Eyes, face, token);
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

    // Polar directions use the same local axes for the two lenses. The
    // master is solved once with both sets of constraints in this frame.
    private const int Nose = 3 * Steps / 4, Stride = 4;
    private static readonly Vector2[] Directions = Enumerable.Range(0, Steps).Select(i =>
    {
        var (x, y) = MathF.SinCos(i * MathF.Tau / Steps);
        return new Vector2(x, y);
    }).ToArray();

    internal static Vector3[][] Calculate(Lens[] pair, SurfaceProfile face, CancellationToken token)
    {
        if (pair.Length != 2 || pair.Any(lens => lens.Outline.Length != Steps)) return [];
        var radii = pair.Select(lens => lens.Outline.Select(p => Vector3.Distance(p, lens.Center)).ToArray()).ToArray();
        var limits = new float[Steps];
        Array.Fill(limits, float.PositiveInfinity);
        for (int eye = 0; eye < 2; eye++)
        {
            var lens = pair[eye];
            var r = radii[eye];
            float previous = SectorLimit(face, lens, r, Nose);
            for (int k = 1; k <= Steps; k++)
            {
                token.ThrowIfCancellationRequested();
                int i = (Nose + k) % Steps;
                float cap = r[i];
                if (k < Steps / 2)
                {
                    float next = SectorLimit(face, lens, r, i);
                    cap += Math.Clamp(Math.Min(previous, next) - r[i], 0, Extension);
                    previous = next;
                }
                limits[i] = Math.Min(limits[i], Math.Min(cap, lens.Limits.Hard[i]));
            }
        }

        var master = Master(limits, token);
        Vector3[][] shifts = [new Vector3[Steps], new Vector3[Steps]];
        for (int eye = 0; eye < 2; eye++)
        for (int i = 0; i < Steps; i++)
        {
            // Recover the independent nasal aperture. A quintic transition
            // joins the common crown and lower arc with zero slope and bend.
            float angle = Math.Abs(i - Nose) * 360f / Steps;
            float t = Math.Clamp((62 - angle) / 47, 0, 1);
            float gain = t * t * t * (10 + t * (6 * t - 15));
            float r = radii[eye][i];
            float finished = float.Lerp(master[i], r, gain);
            shifts[eye][i] = (pair[eye].Outline[i] - pair[eye].Center) * ((finished - r) / r);
        }
        return shifts;
    }

    // Design in reciprocal radius. A line n.p = 1 cuts the silhouette
    // by taking max(1/r, n.direction), so a cut can never undo an earlier
    // clearance limit. Each cut affects a whole arc rather than one point.
    internal static float[] Master(float[] limits, CancellationToken token)
    {
        var inverse = new float[Steps];
        for (int i = 0; i < Steps; i++)
        {
            var d = Directions[i];
            // Rounded, slightly taller at the crown, with a flatter temple.
            float x = Math.Abs(d.X) / (d.X > 0 ? 32 : 30);
            float y = Math.Abs(d.Y) / (d.Y > 0 ? 29 : 28);
            inverse[i] = MathF.Cbrt(x * x * x + y * y * y);
        }

        for (int cut = 0; cut < Steps; cut++)
        {
            token.ThrowIfCancellationRequested();
            float excess = .001f;
            int worst = -1;
            for (int i = 0; i < Steps; i++)
            {
                float over = 1 / inverse[i] - limits[i];
                if (over <= excess) continue;
                worst = i;
                excess = over;
            }
            if (worst < 0) break;

            // Through the tightest point, choose the supporting line
            // that removes the least area from the remaining opening.
            float least = float.PositiveInfinity;
            Vector2 best = default;
            for (int j = -64; j <= 64; j += 2)
            {
                var d = Directions[(worst + j + Steps) % Steps];
                var normal = d / (limits[worst] * Vector2.Dot(d, Directions[worst]));
                float loss = 0;
                for (int k = 0; k < Steps; k += 4)
                {
                    float h = Vector2.Dot(normal, Directions[k]);
                    if (h <= inverse[k]) continue;
                    loss += 1 / (inverse[k] * inverse[k]) - 1 / (h * h);
                }
                if (loss >= least) continue;
                least = loss;
                best = normal;
            }
            for (int i = 0; i < Steps; i++)
                inverse[i] = Math.Max(inverse[i], Vector2.Dot(best, Directions[i]));
        }

        // Average rotated support functions with positive weights. Dividing
        // by the cosine sum preserves straight lines and rounds corners
        // inward. Convexity ensures the result stays inside every cut.
        const int half = Steps / 12;
        var weights = new float[half + 1];
        float norm = 0;
        for (int j = 0; j <= half; j++)
        {
            weights[j] = 1 + MathF.Cos(MathF.PI * j / half);
            norm += (j == 0 ? 1 : 2) * Directions[j].Y * weights[j];
        }
        var result = new float[Steps];
        for (int i = 0; i < Steps; i++)
        {
            float sum = inverse[i] * weights[0];
            for (int j = 1; j <= half; j++)
                sum += weights[j] * (inverse[(i + j) % Steps] + inverse[(i + Steps - j) % Steps]);
            result[i] = Math.Min(limits[i], norm / sum);
        }
        return result;
    }

    // Curvature comb in head coordinates. The tooth points outward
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

    // Any newly covered area starts beyond the old edge's minimum
    // projection onto the bisector. Reserve the full half-sector width
    // when marching out from there. Hard[] still protects the whole fan.
    private static float SectorLimit(SurfaceProfile face, Lens lens, float[] radii, int i)
    {
        int j = (i + 1) % Steps;
        var ray = Vector3.Normalize((lens.Outline[i] - lens.Center) / radii[i] +
            (lens.Outline[j] - lens.Center) / radii[j]);
        float radius = Math.Min(radii[i], radii[j]) * MathF.Cos(MathF.PI / Steps);
        float cap = Math.Max(radii[i], radii[j]) + Extension;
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
