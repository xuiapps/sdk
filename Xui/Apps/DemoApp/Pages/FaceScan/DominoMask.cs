using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

/// <summary>Face-local domino mask, scaled by eye separation. Left and right denote head turns.</summary>
public readonly struct DominoMask(Vector3 leftEye, Vector3 rightEye)
{
    public enum Region { Outside, Front, Transition, LeftTurn, RightTurn, Nose, Coverage }

    private readonly Vector3 center = (leftEye + rightEye) / 2;
    private readonly Vector3 towardRight = Vector3.Normalize(rightEye - leftEye);
    private readonly float ipd = Vector3.Distance(leftEye, rightEye);

    // Front-view outline in units of eye separation. Each column gives the lower and upper
    // limits at that distance from the centerline, shared by both halves of the face.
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

    private static bool InsideOutline(float x, float y)
    {
        for (int i = 1; i < Outline.Length; i++)
        {
            var a = Outline[i - 1];
            var b = Outline[i];
            if (x > b.X) continue;
            float t = (x - a.X) / (b.X - a.X);
            return y >= float.Lerp(a.Bottom, b.Bottom, t) && y <= float.Lerp(a.Top, b.Top, t);
        }
        return false;
    }

    public Region RegionAt(Vector3 vertex)
    {
        if (!(ipd > 0)) return Region.Outside;
        var offset = (vertex - center) / ipd;
        var lateral = Vector3.Dot(offset, towardRight);
        var x = Math.Abs(lateral);
        var y = offset.Y;
        static float Squared(float value) => value * value;
        if (!InsideOutline(x, y)) return Region.Outside;

        // ARKit mesh topology provides the eye openings. Keep the surrounding lid vertices
        // as measured coverage, including at the inner and outer corners.
        bool eyeRim = Squared((x - 0.5f) / 0.27f) + Squared(y / 0.15f) < 1;
        if (eyeRim) return Region.Coverage;

        // The lower edge dips on either side of the bridge, following the inner cheek.
        float bridgeFloor = -0.22f - 0.21f * Math.Clamp(x / 0.35f, 0, 1);
        if (y < bridgeFloor && Squared(x / 0.54f) + Squared((y + 0.34f) / 0.39f) <= 1)
            return Region.Nose;

        // A wide forehead cap tapers into the bridge and flares under the inner eye rims.
        float frontWidth = 0.20f + 0.39f * Math.Clamp((y - 0.13f) / 0.40f, 0, 1)
            + 0.23f * Math.Clamp((-y - 0.02f) / 0.31f, 0, 1);
        if (x <= frontWidth && y >= bridgeFloor && y <= 0.91f - 0.12f * Squared(x / 0.59f))
            return Region.Front;

        // The temple band opens toward the outer mesh edge, including its receding surface.
        float templeTop = 0.32f + 0.75f * Math.Clamp((x - 0.64f) / 0.47f, 0, 1);
        float cheekFloor = -0.30f - 0.19f * Math.Clamp((x - 0.45f) / 0.65f, 0, 1);
        if (x < frontWidth || y < cheekFloor || y > templeTop) return Region.Coverage;
        if (x < frontWidth + 0.16f) return Region.Transition;
        return lateral > 0 ? Region.LeftTurn : Region.RightTurn;
    }

    // Keep source vertex indices for later ARKit frames, and reindex the wireframe onto those vertices.
    public (int[] Vertices, short[] Triangles, Region[] Regions) Select(Vector3[] mesh, short[] triangles)
    {
        var vertices = new List<int>();
        var regions = new List<Region>();
        var remap = new short[mesh.Length];
        Array.Fill(remap, (short)-1);
        for (int i = 0; i < mesh.Length; i++)
        {
            var region = RegionAt(mesh[i]);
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
