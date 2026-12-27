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

    internal static Vector3[][] Calculate(Lens[] pair, Vector3 up, SurfaceProfile face, CancellationToken token)
    {
        if (pair.Length != 2 || pair.Any(lens => lens.Outline.Length != Steps)) return [];
        const int nose = 3 * Steps / 4;
        var radii = pair.Select(lens => lens.Outline.Select(p => Vector3.Distance(p, lens.Center)).ToArray()).ToArray();
        float[][] change = [new float[Steps], new float[Steps]];
        float[][] room = [new float[Steps], new float[Steps]];
        float[][] trim = [new float[Steps], new float[Steps]];

        for (int eye = 0; eye < 2; eye++)
        {
            var lens = pair[eye];
            var r = radii[eye];
            // Start inside the rounded turn, above the vertical nose wall.
            // A chord to twelve o'clock lifts only the hollow of the S.
            float height = lens.Limits.Turn is { } turn ? turn.Wall.Y + .6f * turn.Radius
                : Math.Max(4, (lens.Limits.Dip?.Y ?? 10) * .75f);
            int start = nose;
            while (start < Steps && Vector3.Dot(lens.Outline[start] - lens.Center, up) < height) start++;
            if (start >= Steps - 1) continue;
            var (sx, sy) = MathF.SinCos(start * MathF.Tau / Steps);
            float slope = (r[start] * sy - r[0]) / (r[start] * sx);

            // A measured brow has its own arch. Only replace the concave
            // guide on a clear brow. Ignore hits on the nose and its turn.
            bool browHit = false;
            for (int i = start; i < Steps; i++)
            {
                if (lens.Limits.Hits[i] is not { } hit) continue;
                float x = MathF.Sin(i * MathF.Tau / Steps) * Vector3.Distance(hit, lens.Center);
                if (x >= 6 - lens.Limits.Hard[nose]) browHit = true;
            }

            // Both sectors incident to a vertex must clear any added area.
            float previous = SectorLimit(face, lens, r, start);
            for (int k = start + 1; k < Steps + Steps / 4; k++)
            {
                token.ThrowIfCancellationRequested();
                int i = k % Steps;
                float next = SectorLimit(face, lens, r, i);
                float free = Math.Clamp(Math.Min(previous, next) - r[i], 0, Travel);
                previous = next;
                room[eye][i] = Math.Clamp(lens.Limits.Hard[i] - r[i], 0, free);
                var (x, y) = MathF.SinCos(i * MathF.Tau / Steps);
                float lateral = lens.Limits.HalfIpd + x * r[i];
                trim[eye][i] = Travel * Ease(free / 1.5f) * Ease((lateral - 12) / 10)
                    * Ease((x + .85f) / .45f) * Ease(y / .5f);
                if (k >= Steps || browHit) continue;
                float chord = r[0] / (y - slope * x);
                change[eye][i] = Math.Clamp(chord - r[i], 0, room[eye][i]);
            }
        }

        // Match only the free, outer brow. A close brow on one side must
        // never force the other side to follow its contact line.
        for (int k = nose + 1; k < Steps + Steps / 4; k++)
        {
            int i = k % Steps;
            float match = Math.Min(trim[0][i], trim[1][i]) / Travel;
            if (match <= 0) continue;
            float mean = (radii[0][i] + change[0][i] + radii[1][i] + change[1][i]) * .5f;
            float target = Math.Min(mean, Math.Min(radii[0][i] + room[0][i], radii[1][i] + room[1][i]));
            for (int eye = 0; eye < 2; eye++)
                change[eye][i] = float.Lerp(change[eye][i], Math.Max(-Travel, target - radii[eye][i]), match);
        }

        // Mirror the tighter cheek by trimming the other lens. Fade out
        // toward the temple and before the cheek rolls up into the nose.
        for (int i = Steps / 4; i < nose; i++)
        {
            var (x, y) = MathF.SinCos(i * MathF.Tau / Steps);
            float lower = Ease((-y - .45f) / .35f);
            float lateral = Math.Min(pair[0].Limits.HalfIpd + x * radii[0][i],
                pair[1].Limits.HalfIpd + x * radii[1][i]);
            float weight = lower * Ease((lateral - 12) / 10) * Ease((x + .72f) / .35f);
            int wider = radii[0][i] > radii[1][i] ? 0 : 1;
            change[wider][i] = -weight * Math.Min(Travel, radii[wider][i] - radii[1 - wider][i]);
        }

        Vector3[][] shifts = [new Vector3[Steps], new Vector3[Steps]];
        for (int eye = 0; eye < 2; eye++)
        {
            // Fair the displacement, not the fitted outline. The pinned
            // nose and contact samples are boundaries on every iteration.
            var target = change[eye];
            var current = (float[])target.Clone();
            var next = new float[Steps];
            for (int pass = 0; pass < 80; pass++)
            {
                for (int k = nose + 1; k < Steps + Steps / 4; k++)
                {
                    int i = k % Steps;
                    float mean = (current[(k - 1) % Steps] + current[(k + 1) % Steps]) * .5f;
                    next[i] = Math.Clamp(float.Lerp(mean, target[i], .035f),
                        -trim[eye][i], room[eye][i]);
                }
                (current, next) = (next, current);
            }
            for (int i = 0; i < Steps; i++)
            {
                float move = i > nose || i < Steps / 4 ? current[i] : target[i];
                shifts[eye][i] = (pair[eye].Outline[i] - pair[eye].Center) * (move / radii[eye][i]);
            }
        }
        return shifts;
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
