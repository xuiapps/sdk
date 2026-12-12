using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

/// <summary>Face-local domino mask, scaled by eye separation. Left and right denote head turns.</summary>
public readonly struct DominoMask(Vector3 leftEye, Vector3 rightEye)
{
    public enum Region { Outside, Front, Transition, LeftTurn, RightTurn }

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
        // Two lobes cover the brow and upper cheek, joined across the bridge. Leave eye openings.
        static float Squared(float value) => value * value;
        bool lobe = Squared((x - 0.52f) / 0.60f) + Squared((y + 0.015f) / 0.38f) <= 1;
        bool bridge = x <= 0.22f && y >= -0.26f && y <= 0.23f;
        bool eyeOpening = Squared((x - 0.5f) / 0.27f) + Squared(y / 0.15f) < 1;
        if ((!lobe && !bridge) || eyeOpening || offset.Z < -0.5f) return Region.Outside;
        if (x <= 0.47f) return Region.Front;
        if (x < 0.78f) return Region.Transition;
        return lateral > 0 ? Region.LeftTurn : Region.RightTurn;
    }

    // Keep source vertex indices for later ARKit frames, and reindex the wireframe onto those vertices.
    public (int[] Vertices, short[] Triangles) Select(Vector3[] mesh, short[] triangles)
    {
        var vertices = new List<int>();
        var remap = new short[mesh.Length];
        Array.Fill(remap, (short)-1);
        for (int i = 0; i < mesh.Length; i++)
        {
            if (RegionAt(mesh[i]) == Region.Outside) continue;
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
        return (vertices.ToArray(), selected.ToArray());
    }
}
