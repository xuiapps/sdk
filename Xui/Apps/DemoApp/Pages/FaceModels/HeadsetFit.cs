using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceModels;

/// <summary>First visible skin along the gaze axis. Use the same registration as offline review.</summary>
internal sealed class HeadsetFit
{
    private const int Width = 301, Height = 169;
    private readonly float[] depths = new float[Width * Height];
    internal readonly float HalfIpd;
    internal readonly float Gaze;
    internal readonly Matrix4x4 ToGaze;

    internal HeadsetFit(HeadSurface head, float downDegrees)
    {
        if (head.EyeHalfSpan is < 29 or > 37 || !float.IsFinite(head.EyeHalfSpan) || head.Faces.Count == 0)
            throw new InvalidDataException("Check eye spacing and scan coverage.");
        if (!(downDegrees >= 10 && downDegrees <= 15))
            throw new ArgumentOutOfRangeException(nameof(downDegrees));
        HalfIpd = head.EyeHalfSpan;
        Gaze = downDegrees;
        ToGaze = Matrix4x4.CreateRotationX(-downDegrees * MathF.PI / 180);
        var points = new Vector3[head.Nodes.Length];
        foreach (var k in head.Active)
        {
            var p = Vector3.Transform(head.Nodes[k].Point, ToGaze);
            points[k] = new(Width / 2 - 2 * p.X, Height / 2 + 2 * p.Y, p.Z);
        }
        Array.Fill(depths, float.NegativeInfinity);
        foreach (var (a, b, c) in head.Faces)
            Raster(points[a], points[b], points[c]);
    }

    private void Raster(Vector3 a, Vector3 b, Vector3 c)
    {
        static float Cross(Vector3 u, Vector3 v) => u.X * v.Y - u.Y * v.X;
        var min = Vector3.Max(Vector3.Zero, Vector3.Min(a, Vector3.Min(b, c)));
        var max = Vector3.Min(new Vector3(Width - 1, Height - 1, 0), Vector3.Max(a, Vector3.Max(b, c)));
        float det = Cross(b - a, c - a);
        if (Math.Abs(det) < 1e-6f)
            return;
        for (int y = (int)MathF.Ceiling(min.Y); y <= max.Y; y++)
            for (int x = (int)MathF.Ceiling(min.X); x <= max.X; x++)
            {
                Vector3 p = new(x, y, 0);
                float u = Cross(p - a, c - a) / det, v = Cross(b - a, p - a) / det;
                if (u < -1e-5f || v < -1e-5f || u + v > 1.00001f)
                    continue;
                ref float d = ref depths[y * Width + x];
                d = Math.Max(d, a.Z + u * (b.Z - a.Z) + v * (c.Z - a.Z));
            }
    }

    // Support a finite contact band. Enlarge the relief near steep folds and
    // the nose tip. Missing large regions must not become fabricated pads.
    internal float Contact(Vector2 point)
    {
        float x = Width / 2 + 2 * point.X, y = Height / 2 + 2 * point.Y;
        float sum = 0, mass = 0, limit = float.NegativeInfinity;
        for (int j = (int)y - 5; j <= (int)y + 6; j++)
            for (int i = (int)x - 5; i <= (int)x + 6; i++)
            {
                if ((uint)i >= Width || (uint)j >= Height)
                    continue;
                float d = depths[j * Width + i];
                if (!float.IsFinite(d))
                    continue;
                float r2 = (i - x) * (i - x) + (j - y) * (j - y);
                float w = Math.Max(0, 1 - r2 / 36);
                if (w == 0)
                    continue;
                sum += d * w * w;
                mass += w * w;
                limit = Math.Max(limit, d - .32f * r2);
            }
        if (mass < 1)
            throw new InvalidDataException("Scan missing near the seal. Recapture both sides.");
        float nose = Math.Clamp((18 - Math.Abs(point.X)) / 9, 0, 1) * Math.Clamp((13 - point.Y) / 12, 0, 1);
        float tip = Math.Clamp((-point.Y - 12) / 14, 0, 1);
        return Math.Max(sum / mass, limit) + .4f + nose * (.8f + 2 * tip);
    }
}
