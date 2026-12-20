using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceModels;

/// <summary>Depth-buffered skin rendering shared by the device review and offline inspection.</summary>
internal sealed class SurfaceRaster
{
    private readonly Vector3[] vertices = new Vector3[HeadSurface.Count], colors = new Vector3[HeadSurface.Count];

    internal void Draw(HeadSurface mesh, Matrix4x4 rot, Func<Vector3, Vector3> project,
        int width, int height, byte[] pixels, float[] z, bool[]? highlight = null)
    {
        foreach (int k in mesh.Active)
        {
            var node = mesh.Nodes[k];
            vertices[k] = project(node.Point);
            var n = Vector3.TransformNormal(node.Normal, rot);
            float light = Math.Max(0, Vector3.Dot(n, Vector3.Normalize(new Vector3(-.6f, .8f, 1))));
            colors[k] = mesh.Colors?[k] is { W: > 0 } rgb
                ? new Vector3(rgb.X, rgb.Y, rgb.Z) * (.8f + .2f * light)
                : new Vector3(42, 63, 81) + light * new Vector3(171, 172, 164);
            if (highlight?[k] == true)
                colors[k] = Vector3.Lerp(colors[k], new Vector3(40, 235, 138), .16f);
        }
        foreach (var (i, j, k) in mesh.Faces)
        {
            var a = vertices[i];
            var b = vertices[j];
            var c = vertices[k];
            float det = Cross(b - a, c - a);
            if (Math.Abs(det) < 1e-5f)
                continue;
            for (int y = Math.Max(0, (int)MathF.Min(a.Y, MathF.Min(b.Y, c.Y))); y <= MathF.Max(a.Y, MathF.Max(b.Y, c.Y)) && y < height; y++)
                for (int x = Math.Max(0, (int)MathF.Min(a.X, MathF.Min(b.X, c.X))); x <= MathF.Max(a.X, MathF.Max(b.X, c.X)) && x < width; x++)
                {
                    var offset = new Vector3(x, y, 0) - a;
                    float u = Cross(offset, c - a) / det, v = Cross(b - a, offset) / det, w = 1 - u - v;
                    if (Math.Min(w, Math.Min(u, v)) < -1e-5f)
                        continue;
                    int id = y * width + x;
                    float depth = w * a.Z + u * b.Z + v * c.Z;
                    if (depth <= z[id])
                        continue;
                    z[id] = depth;
                    var color = w * colors[i] + u * colors[j] + v * colors[k];
                    pixels[4 * id] = (byte)color.Z;
                    pixels[4 * id + 1] = (byte)color.Y;
                    pixels[4 * id + 2] = (byte)color.X;
                }
        }
        static float Cross(Vector3 a, Vector3 b) => a.X * b.Y - a.Y * b.X;
    }
}
