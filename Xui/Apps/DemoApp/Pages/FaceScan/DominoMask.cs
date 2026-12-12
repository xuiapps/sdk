using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

/// <summary>Face-local domino mask, scaled by eye separation. Left and right denote head turns.</summary>
public readonly struct DominoMask(Vector3 leftEye, Vector3 rightEye)
{
    public enum Region { Outside, Front, Transition, LeftTurn, RightTurn, NoseRidge, LeftTurnNose, RightTurnNose, Coverage }

    private readonly Vector3 center = (leftEye + rightEye) / 2;
    private readonly Vector3 towardRight = Vector3.Normalize(rightEye - leftEye);
    private readonly float ipd = Vector3.Distance(leftEye, rightEye);

    // Front-view outline in units of eye separation. Each column gives the lower and upper
    // edges of the pose zones. Above the upper edge, capture continues to the mesh boundary.
    private static readonly (float X, float Bottom, float Top)[] Outline =
    [
        (0.00f, -0.72f, 0.85f),
        (0.16f, -0.69f, 0.85f),
        (0.28f, -0.64f, 0.83f),
        (0.40f, -0.55f, 0.82f),
        (0.50f, -0.51f, 0.80f),
        (0.73f, -0.51f, 0.72f),
        (0.95f, -0.47f, 0.58f),
        (1.06f, -0.42f, 0.49f),
        (1.14f, -0.35f, 0.33f),
        (1.18f, -0.23f, 0.19f),
        (1.20f, -0.08f, 0.07f)
    ];

    private static (float Bottom, float Top) OutlineAt(float x)
    {
        for (int i = 1; i < Outline.Length; i++)
        {
            var a = Outline[i - 1];
            var b = Outline[i];
            if (x > b.X) continue;
            float t = (x - a.X) / (b.X - a.X);
            return (float.Lerp(a.Bottom, b.Bottom, t), float.Lerp(a.Top, b.Top, t));
        }
        return (Outline[^1].Bottom, Outline[^1].Top);
    }

    public Region RegionAt(Vector3 vertex)
    {
        if (!(ipd > 0)) return Region.Outside;
        var offset = (vertex - center) / ipd;
        return Classify(Vector3.Dot(offset, towardRight), offset.Y);
    }

    private static Region Classify(float lateral, float y)
    {
        var x = Math.Abs(lateral);
        static float Squared(float value) => value * value;
        var (bottom, top) = OutlineAt(x);
        if (y > top) return Region.Coverage;
        if (x > Outline[^1].X || y < bottom) return Region.Outside;

        // ARKit mesh topology provides the eye openings. Keep the surrounding lid vertices
        // as measured coverage, including at the inner and outer corners.
        bool eyeRim = Squared((x - 0.5f) / 0.27f) + Squared(y / 0.15f) < 1;
        if (eyeRim) return Region.Coverage;

        // A narrow strip along the bridge and tip faces the front camera. The two
        // nasal walls widen toward the wings and are better observed on the near turn.
        if (y <= 0.13f)
        {
            float noseWidth = 0.14f + 0.18f * Math.Clamp(-y / 0.45f, 0, 1);
            if (x <= 0.105f) return Region.NoseRidge;
            if (x <= noseWidth) return lateral > 0 ? Region.LeftTurnNose : Region.RightTurnNose;
            // Under-eye cheek shelf, between the nasal wall and the outer orbital rim.
            if (y < -0.07f && x <= 0.76f && y >= -0.43f)
                return Region.Front;
        }

        // The upper part of the T widens across the central forehead.
        float frontWidth = 0.20f + 0.39f * Math.Clamp((y - 0.13f) / 0.40f, 0, 1);
        if (y > 0.13f && x <= frontWidth && y <= 0.91f - 0.12f * Squared(x / 0.59f))
            return Region.Front;

        // The temple band opens toward the outer mesh edge, including its receding surface.
        float templeTop = 0.32f + 0.75f * Math.Clamp((x - 0.64f) / 0.47f, 0, 1);
        float cheekFloor = -0.30f - 0.19f * Math.Clamp((x - 0.45f) / 0.65f, 0, 1);
        if (x < frontWidth || y < cheekFloor || y > templeTop) return Region.Coverage;
        if (x < frontWidth + 0.16f) return Region.Transition;
        return lateral > 0 ? Region.LeftTurn : Region.RightTurn;
    }

    public static Region? PreferredView(Region region) => region switch
    {
        Region.Front or Region.NoseRidge => Region.Front,
        Region.LeftTurn or Region.LeftTurnNose => Region.LeftTurn,
        Region.RightTurn or Region.RightTurnNose => Region.RightTurn,
        _ => null
    };

    // Nasal surfaces can project substantially closer than the generic fitted mesh.
    // Keep those actual returns. A distant background hit at the silhouette is still excluded.
    public static bool AcceptsDepth(Region region, float fittedMeters, float measuredMeters)
    {
        if (!float.IsFinite(measuredMeters) || measuredMeters <= 0 || measuredMeters > fittedMeters + 0.012f)
            return false;
        return region is Region.NoseRidge or Region.LeftTurnNose or Region.RightTurnNose ||
            measuredMeters >= fittedMeters - 0.012f;
    }

    // Pair vertex IDs on ARKit’s expression-free template before looking at live positions.
    // A centerline vertex is its own reflection. Pairing runs once when a new anchor arrives.
    private Region[] PairedRegions(Vector3[] mesh, Vector3[] neutral, short[] triangles)
    {
        if (mesh.Length != neutral.Length) throw new ArgumentException("Live and neutral topology must match.", nameof(neutral));
        var regions = new Region[mesh.Length];
        if (!(ipd > 0)) return regions;
        var mirror = new int[mesh.Length];
        Array.Fill(mirror, -1);
        for (int i = 0; i < neutral.Length; i++)
        {
            if (mirror[i] >= 0) continue;
            var reflected = neutral[i] with { X = -neutral[i].X };
            int partner = i;
            float closest = Vector3.DistanceSquared(reflected, neutral[i]);
            for (int j = i + 1; j < neutral.Length && closest > 0; j++)
            {
                if (mirror[j] >= 0 || neutral[i].X * neutral[j].X >= 0) continue;
                float distance = Vector3.DistanceSquared(reflected, neutral[j]);
                if (distance >= closest) continue;
                closest = distance;
                partner = j;
            }
            mirror[i] = partner;
            mirror[partner] = i;
            // Average only the coordinates used to assign a label. Measured depth and
            // the live mesh retain the geometry and gaps observed on each side.
            float lateral = Vector3.Dot(mesh[i] - mesh[partner], towardRight) / (2 * ipd);
            float height = ((mesh[i].Y + mesh[partner].Y) / 2 - center.Y) / ipd;
            regions[i] = Classify(lateral, height);
            regions[partner] = regions[i] switch
            {
                Region.LeftTurn => Region.RightTurn,
                Region.RightTurn => Region.LeftTurn,
                Region.LeftTurnNose => Region.RightTurnNose,
                Region.RightTurnNose => Region.LeftTurnNose,
                var shared => shared
            };
        }
        // Grow the painted nasal walls one lateral mesh edge. Read the original labels
        // throughout the pass, so a newly painted neighbor cannot claim a second cell.
        var painted = (Region[])regions.Clone();
        void PaintNeighbor(int from, int to)
        {
            if (regions[from] is not (Region.LeftTurnNose or Region.RightTurnNose) ||
                regions[to] is Region.Outside or Region.NoseRidge ||
                neutral[from].X * neutral[to].X <= 0) return;
            float outward = Math.Abs(neutral[to].X) - Math.Abs(neutral[from].X);
            if (outward <= Math.Abs(neutral[to].Y - neutral[from].Y)) return;
            painted[to] = regions[from];
            painted[mirror[to]] = regions[mirror[from]];
        }
        for (int i = 0; i < triangles.Length; i += 3)
        {
            for (int edge = 0; edge < 3; edge++)
            {
                int a = triangles[i + edge], b = triangles[i + (edge + 1) % 3];
                PaintNeighbor(a, b);
                PaintNeighbor(b, a);
            }
        }
        return painted;
    }

    // Keep source vertex indices for later ARKit frames, and reindex the wireframe onto those vertices.
    public (int[] Vertices, short[] Triangles, Region[] Regions) Select(Vector3[] mesh, short[] triangles, Vector3[] neutral)
    {
        var paired = PairedRegions(mesh, neutral, triangles);
        var vertices = new List<int>();
        var regions = new List<Region>();
        var remap = new short[mesh.Length];
        Array.Fill(remap, (short)-1);
        for (int i = 0; i < mesh.Length; i++)
        {
            var region = paired[i];
            if (region == Region.Outside) continue;
            regions.Add(region);
            remap[i] = checked((short)vertices.Count);
            vertices.Add(i);
        }
        var selected = new List<short>();
        for (int i = 0; i < triangles.Length; i += 3)
        {
            short a = remap[triangles[i]], b = remap[triangles[i + 1]], c = remap[triangles[i + 2]];
            if (a < 0 || b < 0 || c < 0) continue;
            selected.Add(a); selected.Add(b); selected.Add(c);
        }
        return (vertices.ToArray(), selected.ToArray(), regions.ToArray());
    }
}
