using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceModels;

/// <summary>Depth-only measurements in the open shot's coordinate system (mm).</summary>
internal sealed class LidPatch
{
    internal const float EyeRadius = 11, LidThickness = 3;
    private const float IrisRadius = 7.5f, OuterRadius = 12.5f;
    private readonly HeadSurface patch = new();
    private readonly SurfaceProfile lids;

    internal LidPatch(HeadSurface closed, Matrix4x4 toOpen)
    {
        // The separate, denoised lid burst never votes on the rest of the face.
        // Reuse its measured triangles, including gaps, in the open-eye XY plane.
        foreach (int i in closed.Active)
        {
            var v = closed.Nodes[i];
            var point = Vector3.Transform(v.Point, toOpen);
            if (Math.Abs(point.Y) <= OuterRadius + 5 && Math.Abs(Math.Abs(point.X) - closed.EyeHalfSpan) <= OuterRadius + 5)
                patch.Nodes[i] = v with { Point = point };
        }
        foreach (var face in closed.Faces)
            if (patch.Nodes[face.A].Frames > 0 && patch.Nodes[face.B].Frames > 0 && patch.Nodes[face.C].Frames > 0)
                patch.Faces.Add(face);
        lids = new SurfaceProfile(patch, traceNose: false);
    }

    internal float CenterDepth(float eyeX)
    {
        // Take the median near the optical axis. Averaging the whole disc
        // would bias the apex backwards on a curved lid.
        Span<float> depths = stackalloc float[29];
        int n = 0;
        for (int y = -3; y <= 3; y++)
        for (int x = -3; x <= 3; x++)
            if (x * x + y * y <= 9 && lids.Over(eyeX + x, y) is { } hit)
                depths[n++] = hit.Point.Z;
        if (n < 15) throw new InvalidDataException("Too little eyelid depth. Scan again with both eyes gently closed for the second tap.");
        depths[..n].Sort();
        return (depths[(n - 1) / 2] + depths[n / 2]) * .5f - LidThickness - EyeRadius;
    }

    internal static float Weight(float radius)
    {
        float t = Math.Clamp((OuterRadius - radius) / (OuterRadius - IrisRadius), 0, 1);
        return t * t * (3 - 2 * t);
    }

    internal void Apply(HeadSurface mesh)
    {
        for (int y = -12; y <= 12; y++)
        for (int u = -HeadSurface.Half; u <= HeadSurface.Half; u++)
        {
            int k = HeadSurface.Id(u, y);
            var v = mesh.Nodes[k];
            var eye = mesh.EyeCenter(u > 0 ? 1 : -1);
            // An open-eye return may be missing over the iris. Locate its
            // chart column at the estimated iris depth, then require a real
            // lid triangle there before adding any geometry.
            var p = v.Frames == 0 ? HeadSurface.Position(u, y, HeadSurface.Axis + eye.Z + EyeRadius) : v.Point;
            float radius = new Vector2(p.X - eye.X, y).Length();
            float weight = Weight(radius);
            if (weight <= 0 || (v.Frames == 0 && radius > IrisRadius)) continue;
            if (lids.Over(p.X, y) is not { } hit) continue;
            p.Z = float.Lerp(p.Z, hit.Point.Z - LidThickness, weight);
            if (v.Frames == 0) v = patch.Nodes[hit.Face.A] with { Views = 0 };
            mesh.Nodes[k] = v with { Point = p, Views = v.Views | (1 << FaceModel.LidView) };
        }
    }
}
