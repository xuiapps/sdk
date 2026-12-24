using System.Numerics;
using static Xui.Apps.DemoApp.Pages.FaceModels.HeadSurface;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>Head-local eye walls and two closed, planar lens solids, in mm.</summary>
internal sealed class MaskOptics
{
    internal const float Thickness = 2;
    internal const int BendSteps = 8;
    internal Vector3[] Wall { get; }
    internal Vector3[] Normals { get; }
    internal List<Triangle> Faces { get; } = [];
    internal Vector3[] Glass { get; }
    internal List<Triangle> Caps { get; } = [];
    internal List<Triangle> Edges { get; } = [];

    internal MaskOptics(TempleMesh mask, MaskLenses lenses)
    {
        var wall = new List<Vector3>();
        var glass = new List<Vector3>();
        foreach (var (side, rim) in mask.EyeRims)
        {
            var lens = lenses.Eyes[side < 0 ? 0 : 1];
            BuildWall(wall, mask, rim, side, lenses, lens);
            Extrude(glass, lens, side, lenses.Plane.Normal);
        }
        Glass = glass.ToArray();
        Wall = wall.ToArray();
        Normals = new Vector3[Wall.Length];
        foreach (var (a, b, c) in Faces)
        {
            var n = Vector3.Cross(Wall[b] - Wall[a], Wall[c] - Wall[a]);
            Normals[a] += n;
            Normals[b] += n;
            Normals[c] += n;
        }
        for (int i = 0; i < Normals.Length; i++)
            Normals[i] = Unit(Normals[i], Vector3.UnitZ);
    }

    private static Vector3 Unit(Vector3 v, Vector3 fallback) =>
        v.LengthSquared() > 1e-10f ? Vector3.Normalize(v) : fallback;

    private void BuildWall(List<Vector3> points, TempleMesh mask, int[] rim, int side,
        MaskLenses lenses, MaskLenses.Lens lens)
    {
        int n = rim.Length, steps = lens.Outline.Length;
        var plane = lenses.Plane;
        // Start by the temple and walk up to the brow, opposite to the
        // clockwise lens samples. Unwrap the angle and preserve cyclic order
        // even at a concave nose pad where two points can share a meridian.
        int Id(int i) => rim[(MaskBands.TempleRow + i + n) % n];
        Vector3 P(int i) => mask.Points[Id(i)];
        var stations = new int[n + 1];
        var inward = new Vector3[n];
        for (int i = 0; i < n; i++)
        {
            var delta = P(i) - lens.Center;
            float angle = MathF.Atan2(Vector3.Dot(delta, plane.Up), side * delta.X);
            float turns = angle / MathF.Tau;
            turns += MathF.Round((float)i / n - turns);
            int k = (int)MathF.Round(steps * turns);
            stations[i] = i == 0 ? k : Math.Clamp(k, stations[i - 1] + 1, stations[0] + steps - (n - i));
            var along = Unit(P(i + 1) - P(i - 1), plane.Up);
            var normal = mask.Normals[Id(i)];
            inward[i] = Unit(side * Vector3.Cross(normal, along), -side * Vector3.UnitX);
        }
        stations[n] = stations[0] + steps;
        Vector3 Target(int k) => lens.Outline[(steps * 5 / 4 - k + steps) % steps];

        int start = points.Count;
        int At(int i, int j) => start + (i % n) * (BendSteps + 1) + j;
        void Face(int a, int b, int c) => Faces.Add(side > 0 ? new(a, b, c) : new(a, c, b));
        for (int i = 0; i < n; i++)
        {
            var p = P(i);
            var target = Target(stations[i]);
            float lateral = Math.Clamp(.5f + side * (p.X - lens.Center.X) / 60, 0, 1);
            float radius = 2 + 8 * lateral * lateral * (3 - 2 * lateral);
            // Limit the roll where adjacent inward tangents converge tightly.
            for (int step = -1; step <= 1; step += 2)
            {
                int j = (i + n + step) % n;
                float change = Vector3.Distance(inward[i], inward[j]);
                if (change > .001f)
                    radius = Math.Min(radius, .65f * Vector3.Distance(P(j), p) / change);
            }
            var bend = new Bend(p, inward[i], target, radius);
            for (int j = 0; j <= BendSteps; j++)
                points.Add(bend.At((float)j / BendSteps));
        }

        // Join the coarse rolled rim to every vertex of the exact green edge.
        // Each station has a straight ruling tangent to its circular arc.
        int edge = points.Count;
        for (int k = 0; k < steps; k++) points.Add(Target(stations[0] + k));
        int End(int k) => edge + (k - stations[0]) % steps;
        for (int i = 0; i < n; i++)
        {
            for (int j = 0; j < BendSteps; j++)
            {
                Face(At(i, j), At(i + 1, j), At(i + 1, j + 1));
                Face(At(i + 1, j + 1), At(i, j + 1), At(i, j));
            }
            int a = At(i, BendSteps), b = At(i + 1, BendSteps);
            int mid = (stations[i] + stations[i + 1]) / 2;
            Face(a, b, End(mid));
            for (int k = stations[i]; k < stations[i + 1]; k++)
                Face(k < mid ? a : b, End(k + 1), End(k));
        }
    }

    // In the plane of the entry tangent and destination, the circle center
    // is (0, r). Solve (target - exit) dot radiusAtExit = 0 for the first
    // forward tangent. Leave a straight span even on a short nasal wall.
    internal readonly struct Bend
    {
        private readonly Vector3 start, tangent, axis;
        private readonly float sweep, radius;

        internal Bend(Vector3 start, Vector3 tangent, Vector3 target, float desiredRadius)
        {
            this.start = start;
            this.tangent = tangent;
            var delta = target - start;
            float x = Vector3.Dot(delta, tangent);
            var perpendicular = delta - tangent * x;
            float y = perpendicular.Length();
            axis = Unit(perpendicular, Vector3.UnitZ);
            radius = Math.Min(desiredRadius, .4f * delta.Length());
            float d = MathF.Sqrt(x * x + (y - radius) * (y - radius));
            sweep = d < 1e-6f ? 0 : MathF.Atan2(y - radius, x) + MathF.Asin(Math.Clamp(radius / d, 0, 1));
            if (sweep < -1e-5f) sweep += MathF.Tau;
        }

        internal Vector3 At(float t)
        {
            var (sin, cos) = MathF.SinCos(t * sweep);
            return start + radius * (sin * tangent + (1 - cos) * axis);
        }
    }

    private void Extrude(List<Vector3> points, MaskLenses.Lens lens, int side, Vector3 normal)
    {
        int n = lens.Outline.Length, back = points.Count, front = back + n + 1;
        var offset = Thickness * normal;
        points.Add(lens.Center);
        points.AddRange(lens.Outline);
        points.Add(lens.Center + offset);
        foreach (var p in lens.Outline) points.Add(p + offset);
        for (int i = 0; i < n; i++)
        {
            int a = 1 + i, b = 1 + (i + 1) % n;
            if (side < 0) (a, b) = (b, a);
            Caps.Add(new(back, back + a, back + b));
            Caps.Add(new(front, front + b, front + a));
            Edges.Add(new(back + b, back + a, front + a));
            Edges.Add(new(front + a, front + b, back + b));
        }
    }
}
