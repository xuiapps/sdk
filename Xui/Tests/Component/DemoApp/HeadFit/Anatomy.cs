using Xui.Apps.DemoApp.Pages.FaceModels;
using System.Numerics;
using static Xui.Apps.DemoApp.Pages.FaceModels.HeadSurface;

namespace Xui.Tests.DemoApp.HeadFit;

internal sealed class Anatomy : SurfaceProfile
{
    internal record Coverage(string Eye, float BearingDegrees, float HalfAngleDegrees, Vector3 AtPlane, bool Limited);
    internal Dictionary<string, Vector3> Eyes { get; } = [];
    internal List<Coverage> Sight { get; } = [];

    internal Anatomy(HeadSurface surface) : base(surface)
    {
        if (Over(0, 40) is { } forehead)
            Marks.Add("Forehead", forehead);
        foreach (int side in new[] { -1, 1 })
            Side(side);
        if (Marks.TryGetValue("NoseRoot", out var root))
        {
            // Trace over both brows, then return up the bridge. Front projection
            // follows the measured nose rather than taking a chord through it.
            var loop = Sample(960, t =>
            {
                float x = 68 * MathF.Cos(t), y = 6 + 38 * MathF.Sin(t);
                if (y < 0)
                    y += (root.Point.Y + 24) * MathF.Exp(-x * x / 340);
                return Over(x, y);
            });
            Paths.Add(new("VR", loop));
        }
    }

    private static Hit?[] Sample(int count, Func<float, Hit?> sample) =>
        Enumerable.Range(0, count + 1).Select(i => sample(i * MathF.Tau / count)).ToArray();

    private void Side(int side)
    {
        string name = side > 0 ? "Left" : "Right";
        float eye = side * mesh.EyeHalfSpan;
        Eyes[name] = new(eye, 0, 0);
        var brow = Enumerable.Range(9, 21).Select(y => Over(eye, y)).OfType<Hit>().ToArray();
        if (brow.Length > 10)
        {
            float peak = brow.Max(h => h.Point.Z);
            float Weight(Hit h) => MathF.Exp((h.Point.Z - peak) * 2);
            float y = brow.Sum(h => h.Point.Y * Weight(h)) / brow.Sum(Weight);
            if (Over(eye, y) is { } mark)
                Marks[name + "Brow"] = mark;
        }
        if (Over(eye, -22) is { } cheek)
            Marks[name + "Cheek"] = cheek;
        if (Over(-38, 0, side) is { } temple)
            Marks[name + "Temple"] = temple;
        Paths.Add(new(name + "Goggle", Sample(288, t =>
            Over(eye + side * (2 + 23 * MathF.Cos(t)), -2 + 17 * MathF.Sin(t)))));
        // Estimate the visible outer ear from lateral prominence relative to
        // the adjacent temple. This cannot identify the canal behind a fold.
        var patch = new List<Vector3>();
        for (int y = -46; y <= 6; y += 2)
        {
            if (Over(-61, y, side) is not { } basePoint)
                continue;
            for (int z = -78; z >= -117; z -= 2)
                if (Over(z, y, side) is { } h && side * (h.Point.X - basePoint.Point.X) > 6)
                    patch.Add(h.Point);
        }
        float endZ = -76, endY = 5;
        if (patch.Count >= 30)
        {
            float centerZ = patch.Average(p => p.Z), centerY = patch.Average(p => p.Y);
            // The mean can land in a real scan gap. Anchor to the closest
            // supported patch sample, keeping the estimate explicitly provisional.
            var closest = patch.MinBy(p => Vector2.DistanceSquared(new(p.Y, p.Z), new(centerY, centerZ)));
            var center = Over(closest.Z, closest.Y, side);
            if (center is not null)
            {
                Marks[name + "EarEstimate"] = center;
                centerZ = center.Point.Z;
                centerY = center.Point.Y;
                endZ = centerZ;
                endY = patch.Max(p => p.Y) + 3;
                Paths.Add(new(name + "Audio", Sample(200, t =>
                    Over(centerZ + 27 * MathF.Cos(t), centerY + 36 * MathF.Sin(t), side))));
            }
        }
        foreach (bool strap in new[] { true, false })
        {
            var line = new List<Hit?>();
            float startY = strap ? 16 : 3;
            var front = Over(side * 59, startY);
            if (front is null)
                continue;
            for (int i = 0; i <= 85; i++)
            {
                float t = i / 85f;
                line.Add(Over(float.Lerp(front.Point.Z, endZ, t), float.Lerp(startY, strap ? endY + 14 : endY, t), side));
            }
            Paths.Add(new(name + (strap ? "Strap" : "Arm"), line.ToArray()));
        }
        TraceSight(name, eye);
    }

    // Geometric envelope for a specified aperture, not a visual-field measurement.
    // Intersect vertical radial half-planes through the pupil with mesh triangles.
    private void TraceSight(string eye, float x)
    {
        const float reach = 15, cap = 75 * MathF.PI / 180;
        var origin = new Vector3(x, 0, 12);
        var near = mesh.Faces.Where(t => Math.Max(P(t.A).Z, Math.Max(P(t.B).Z, P(t.C).Z)) > origin.Z).ToArray();
        for (int i = 0; i < 48; i++)
        {
            float a = MathF.Tau * i / 48;
            var radial = new Vector3(MathF.Cos(a), MathF.Sin(a), 0);
            var cross = new Vector3(-radial.Y, radial.X, 0);
            float limit = MathF.Tan(cap);
            void Edge(Vector3 p, Vector3 q)
            {
                float b = Vector3.Dot(p, cross), c = Vector3.Dot(q, cross);
                if (b * c > 0 || b == c)
                    return;
                var h = Vector3.Lerp(p, q, b / (b - c));
                float r = Vector3.Dot(h, radial);
                if (h.Z > 0 && r > 6)
                    limit = Math.Min(limit, r / h.Z);
            }
            foreach (var t in near)
            {
                var a0 = P(t.A) - origin;
                if (Math.Abs(Vector3.Dot(a0, cross)) > 6)
                    continue;
                var b = P(t.B) - origin;
                var c = P(t.C) - origin;
                Edge(a0, b);
                Edge(b, c);
                Edge(c, a0);
            }
            Sight.Add(new(eye, i * 7.5f, MathF.Atan(limit) * 180 / MathF.PI,
                origin + Vector3.UnitZ * reach + radial * (limit * reach), limit < MathF.Tan(cap)));
        }
    }
}
