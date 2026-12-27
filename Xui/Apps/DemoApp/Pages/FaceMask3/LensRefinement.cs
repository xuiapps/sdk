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
        var offset = EyeRadius * source.Plane.Normal;
        shifts = Calculate(source.Eyes, face, [
            LensField.FromPupil(source.Plane, plan.Surface.EyeCenter(-1) + offset),
            LensField.FromPupil(source.Plane, plan.Surface.EyeCenter(1) + offset)
        ], token);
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

    private const int HalfWindow = Steps / 8;
    private static readonly float[] Window = Enumerable.Range(-HalfWindow, 2 * HalfWindow + 1)
        .Select(j => (1 + MathF.Cos(MathF.PI * j / HalfWindow)) / (2 * HalfWindow)).ToArray();

    internal static Vector3[][] Calculate(Lens[] pair, SurfaceProfile face, LensField[] fields, CancellationToken token)
    {
        if (pair.Length != 2 || pair.Any(lens => lens.Outline.Length != Steps) ||
            fields.Length != 2 || fields.Any(f => f.Relief <= 0)) return [];
        var radii = pair.Select(lens => lens.Outline.Select(p => Vector3.Distance(p, lens.Center)).ToArray()).ToArray();
        var master = Design(pair, radii, face, token);
        Vector3[][] shifts = [new Vector3[Steps], new Vector3[Steps]];
        for (int eye = 0; eye < 2; eye++)
        {
            var lens = pair[eye];
            var other = pair[1 - eye];
            var outward = Vector3.Normalize(other.Outline[Steps / 4] - other.Center);
            var up = Vector3.Normalize(other.Outline[0] - other.Center);
            var protect = new float[Steps];
            for (int i = 0; i < Steps; i++)
            {
                // Would the opposite eye still see past this edge of the
                // designer lens? Transfer the ray exactly as in the blue overlay.
                var ray = (lens.Outline[i] - lens.Center) / radii[eye][i];
                var edge = lens.Center + ray * master[i];
                var q = fields[1 - eye].Transfer(fields[eye], edge) - other.Center;
                float angle = MathF.Atan2(Vector3.Dot(q, outward), Vector3.Dot(q, up));
                float index = angle * Steps / MathF.Tau + Steps;
                int j = (int)index;
                var r = radii[1 - eye];
                float inset = float.Lerp(r[j % Steps], r[(j + 1) % Steps], index - j) - q.Length();

                // Feather across the opposite rim over an 8 mm interval.
                protect[i] = Smooth((inset + 4) / 8);
            }

            // Average the preference over a broad arc before moving any
            // vertices. This avoids tracing small dents in the opposite rim.
            for (int i = 0; i < Steps; i++)
            {
                float weight = 0;
                for (int j = 0; j < Window.Length; j++)
                    weight += protect[(i + Steps + j - HalfWindow) % Steps] * Window[j];

                var d = Directions[i];
                float nasal = Smooth(.5f - d.X / MathF.Sqrt(2));
                float blend = Math.Clamp(1 - nasal * nasal * weight, 0, 1);
                float r = radii[eye][i];
                float target = float.Lerp(r, master[i], blend);
                if (d.Y < 0)
                    target = LowerRim(d, r, target, radii[eye][Steps / 2], weight);
                shifts[eye][i] = (lens.Outline[i] - lens.Center) * ((target - r) / r);
            }
        }
        return shifts;

        static float LowerRim(Vector2 d, float fit, float target, float belowPupil, float stereo)
        {
            // Carry the fitted nose wall down to a line rising toward
            // the temple. Ease the 1:5 slope to 1:20 where both eyes
            // need the opening. The line meets the downward ray 0.5 mm
            // beyond the fit so rounding the join costs little aperture.
            float slope = float.Lerp(.2f, .05f, stereo);
            float projected = -d.Y + d.X * slope;
            if (projected <= 0) return target;
            float cap = (belowPupil + .5f) / projected;

            // A smooth minimum rounds the corner inside both limits.
            float width = Math.Min(2, Math.Min(fit, cap));
            float join = Math.Max(0, width - Math.Abs(cap - fit));
            float cheek = Math.Min(cap, fit) - join * join / (4 * width);

            // When the cheek already takes 4 mm of the opening, keep the
            // shared curve. Fade back to it before the mirrored temple arc.
            float room = Smooth((belowPupil - (HalfHeight - 4)) / 4);
            float arc = Smooth(-d.Y * 2) * Smooth((Directions[Steps / 8].X - d.X) / .4f);
            return float.Lerp(target, cheek, room * arc);
        }

        static float Smooth(float value)
        {
            float t = Math.Clamp(value, 0, 1);
            return t * t * (3 - 2 * t);
        }
    }

    internal static float[] Design(Lens[] pair, float[][] radii, SurfaceProfile face, CancellationToken token)
    {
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

        return Master(limits, token);
    }

    // Design in reciprocal radius. A line n.p = 1 cuts the silhouette
    // by taking max(1/r, n.direction), so a cut can never undo an earlier
    // clearance limit. Each cut affects a whole arc rather than one point.
    private static float[] Master(float[] limits, CancellationToken token)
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
