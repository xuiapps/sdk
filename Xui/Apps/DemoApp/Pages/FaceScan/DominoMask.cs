using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

/// <summary>Face-local domino mask, scaled by eye separation. Left and right denote head turns.</summary>
public readonly struct DominoMask(Vector3 leftEye, Vector3 rightEye)
{
    public enum Region { Outside, Front, Transition, LeftTurn, RightTurn, Nose }

    private readonly Vector3 center = (leftEye + rightEye) / 2;
    private readonly Vector3 towardRight = Vector3.Normalize(rightEye - leftEye);
    private readonly float ipd = Vector3.Distance(leftEye, rightEye);

    public Region RegionAt(Vector3 vertex)
    {
        if (!(ipd > 0)) return Region.Outside;
        var offset = (vertex - center) / ipd;
        var lateral = Vector3.Dot(offset, towardRight);
        var x = Math.Abs(lateral);
        var y = offset.Y;
        static float Squared(float value) => value * value;
        bool eyeOpening = Squared((x - 0.5f) / 0.27f) + Squared(y / 0.15f) < 1;
        if (eyeOpening) return Region.Outside;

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
        if (x < frontWidth || y < cheekFloor || y > templeTop) return Region.Outside;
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
