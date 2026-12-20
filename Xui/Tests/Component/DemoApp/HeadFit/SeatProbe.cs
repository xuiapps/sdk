using Xui.Apps.DemoApp.Pages.FaceModels;
using System.Numerics;
using static Xui.Apps.DemoApp.Pages.FaceModels.HeadSurface;

namespace Xui.Tests.DemoApp.HeadFit;

/// <summary>Move a rigid copy of the first surface's guide against a separate
/// reconstruction. Positive distance along the outward normal means interference.</summary>
internal sealed class SeatProbe
{
    internal sealed record Trial(string Pose, Matrix4x4 Transform, Dictionary<string, float?[]> Depths);
    public List<Trial> Trials { get; } = [];
    public Dictionary<string, Vector3?[]> Reference { get; } = [];

    internal SeatProbe(Anatomy sourcePlan, HeadSurface source, HeadSurface target)
    {
        const float degree = MathF.PI / 180;
        Trials.Add(new("Neutral", Matrix4x4.Identity, []));
        foreach (int d in new[] { -1, 1 })
        {
            Trials.Add(new(d < 0 ? "Right 1 mm" : "Left 1 mm", Matrix4x4.CreateTranslation(d, 0, 0), []));
            Trials.Add(new(d < 0 ? "Down 1 mm" : "Up 1 mm", Matrix4x4.CreateTranslation(0, d, 0), []));
            Trials.Add(new(d < 0 ? "In 1 mm" : "Out 1 mm", Matrix4x4.CreateTranslation(0, 0, d), []));
            Trials.Add(new(d < 0 ? "Pitch up 1°" : "Pitch down 1°", Matrix4x4.CreateRotationX(d * degree), []));
            Trials.Add(new(d < 0 ? "Yaw right 1°" : "Yaw left 1°", Matrix4x4.CreateRotationY(d * degree), []));
            Trials.Add(new($"Roll {d}°", Matrix4x4.CreateRotationZ(d * degree), []));
        }
        var index = new TriangleIndex(target);
        foreach (var guide in sourcePlan.Paths)
        {
            if (guide.Name == "Ridge") continue;
            Reference.Add(guide.Name, guide.Samples.Select(h => h?.Point).ToArray());
            foreach (var trial in Trials)
            {
                var values = new float?[guide.Samples.Length];
                for (int i = 0; i < guide.Samples.Length; i++)
                {
                    if (guide.Samples[i] is not { } sample) continue;
                    var (a, b, c) = sample.Face;
                    var w = sample.Barycentric;
                    var normal = Vector3.Normalize(source.Nodes[a].Normal * w.X +
                        source.Nodes[b].Normal * w.Y + source.Nodes[c].Normal * w.Z);
                    values[i] = index.Intersect(Vector3.Transform(sample.Point, trial.Transform),
                        Vector3.TransformNormal(normal, trial.Transform));
                }
                trial.Depths.Add(guide.Name, values);
            }
        }
    }

    /// <summary>Signed line intersection against actual facets. Bounding boxes
    /// are indexed in 3D so a temple works the same way as the forehead.</summary>
    internal sealed class TriangleIndex
    {
        private const float Cell = 5, Reach = 4;
        private readonly HeadSurface mesh;
        private readonly Dictionary<(int, int, int), List<Triangle>> cells = [];
        private static int Bin(float v) => (int)MathF.Floor(v / Cell);

        internal TriangleIndex(HeadSurface mesh)
        {
            this.mesh = mesh;
            foreach (var t in mesh.Faces)
            {
                var a = mesh.Nodes[t.A].Point;
                var b = mesh.Nodes[t.B].Point;
                var c = mesh.Nodes[t.C].Point;
                var lo = Vector3.Min(a, Vector3.Min(b, c));
                var hi = Vector3.Max(a, Vector3.Max(b, c));
                for (int x = Bin(lo.X); x <= Bin(hi.X); x++)
                for (int y = Bin(lo.Y); y <= Bin(hi.Y); y++)
                for (int z = Bin(lo.Z); z <= Bin(hi.Z); z++)
                {
                    var key = (x, y, z);
                    if (!cells.TryGetValue(key, out var faces)) cells[key] = faces = [];
                    faces.Add(t);
                }
            }
        }

        internal float? Intersect(Vector3 origin, Vector3 axis)
        {
            float? best = null;
            var extent = Reach * Vector3.Abs(axis);
            var lo = origin - extent;
            var hi = origin + extent;
            for (int x = Bin(lo.X); x <= Bin(hi.X); x++)
            for (int y = Bin(lo.Y); y <= Bin(hi.Y); y++)
            for (int z = Bin(lo.Z); z <= Bin(hi.Z); z++)
            {
                if (!cells.TryGetValue((x, y, z), out var faces)) continue;
                foreach (var t in faces)
                {
                    var a = mesh.Nodes[t.A].Point;
                    var ab = mesh.Nodes[t.B].Point - a;
                    var ac = mesh.Nodes[t.C].Point - a;
                    var n = Vector3.Cross(ab, ac);
                    float det = Vector3.Dot(axis, n);
                    // Exclude back faces, grazing hits and unrelated folds.
                    if (det <= .5f * n.Length()) continue;
                    float distance = Vector3.Dot(a - origin, n) / det;
                    if (Math.Abs(distance) > Reach || best.HasValue && Math.Abs(distance) >= Math.Abs(best.Value))
                        continue;
                    var offset = origin + axis * distance - a;
                    float u = Vector3.Dot(Vector3.Cross(offset, ac), axis) / det;
                    float v = Vector3.Dot(Vector3.Cross(ab, offset), axis) / det;
                    if (u >= -1e-5f && v >= -1e-5f && u + v <= 1.00001f)
                        best = distance;
                }
            }
            return best;
        }
    }
}
