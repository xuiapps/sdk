using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceModels;

/// <summary>One open skin sheet. The central chart follows the nose, the outer
/// charts wrap around the temples so the side and front do not collapse into one column.</summary>
internal sealed class HeadSurface
{
    internal const int Half = 190, Bottom = -62, Top = 78, Width = 2 * Half + 1;
    internal const int Count = Width * (Top - Bottom + 1);
    internal const float Join = 50, Flat = 28;
    internal const float Axis = 62;
    private const float Scale = 55;
    // Project forward over the central face and radially around each temple.
    internal static Vector3 ProjectionOrigin(Vector3 p) => new(Math.Clamp(p.X, -Flat, Flat), p.Y, -Axis);
    internal static int Id(int u, int y) => (y - Bottom) * Width + u + Half;
    internal static int U(int id) => id % Width - Half;
    internal static int Y(int id) => id / Width + Bottom;
    // Fan the middle 50 columns out at the tip and in at the alar crease.
    // Knots stay ordered at all depths and the two maps are exact inverses.
    private static float Knot(float z, float y)
    {
        float t = Math.Clamp((10 - y) / 35, 0, 1);
        return Math.Clamp(7 + .46f * (z - 6 - 11 * t), 4, 23);
    }

    internal static Vector3 Position(float u, float y, float radius)
    {
        if (Math.Abs(u) <= Join)
        {
            float x = Knot(radius - Axis, y), b = Math.Abs(u);
            float offset = b < 24 ? x * b / 24 : x + (Flat - x) * (b - 24) / (Join - 24);
            return new(MathF.CopySign(offset, u), y, radius - Axis);
        }
        float a = (Math.Abs(u) - Join) / Scale;
        return new(MathF.CopySign(Flat + radius * MathF.Sin(a), u), y, radius * MathF.Cos(a) - Axis);
    }

    internal static (float U, float Radius) Chart(Vector3 p)
    {
        float side = Math.Abs(p.X) - Flat, z = p.Z + Axis;
        if (side <= 0)
        {
            float x = Knot(p.Z, p.Y), b = Math.Abs(p.X);
            float u = b < x ? 24 * b / x : 24 + (Join - 24) * (b - x) / (Flat - x);
            return (MathF.CopySign(u, p.X), z);
        }
        return (MathF.CopySign(Join + Scale * MathF.Atan2(side, z), p.X), MathF.Sqrt(side * side + z * z));
    }

    internal readonly record struct Vertex(Vector3 Point, Vector3 Normal, int Frames, int Views, float Spread, float Smoothing);
    internal readonly record struct Triangle(int A, int B, int C);
    internal Vertex[] Nodes { get; } = new Vertex[Count];
    internal List<Triangle> Faces { get; } = [];
    internal int[] Active { get; private set; } = [];
    // RGB in camera byte units. W is zero when no accepted observation supplied color.
    internal Vector4[]? Colors { get; private init; }
    internal float EyeHalfSpan { get; private init; }

    private float leftDepth, rightDepth;
    internal Vector3 EyeCenter(int side) => new(side * EyeHalfSpan, 0, side > 0 ? leftDepth : rightDepth);
    internal float EyeMidDepth => (leftDepth + rightDepth) * .5f;

    private struct Accumulator
    {
        public float Mass, Sum;
        public void Add(float radius, float weight)
        {
            if (weight <= 0)
                return;
            Sum += radius * weight;
            Mass += weight;
        }
    }

    // One vote per frame and node, independent of pixel density. The second pass
    // limits the effect of depth discontinuities at grazing angles.
    private static Accumulator[] Raster(RegisteredFrame frame, Vector4[]? colors)
    {
        var grid = new Accumulator[Count];
        foreach (ref readonly var sample in frame.Frame.Samples.AsSpan())
        {
            var p = Vector3.Transform(sample.Position, frame.ToLocal);
            if (p.Y <= Bottom || p.Y >= Top || Math.Abs(p.X) > 112 || p.Z is < -139 or > 70)
                continue;
            var (u, radius) = Chart(p);
            if (Math.Abs(u) >= Half || radius is < 28 or > 132)
                continue;
            int x = (int)MathF.Floor(u), y = (int)MathF.Floor(p.Y);
            int k = Id(x, y);
            float a = u - x, b = p.Y - y;
            float tl = (1 - a) * (1 - b), tr = a * (1 - b), bl = (1 - a) * b, br = a * b;
            grid[k].Add(radius, tl);
            grid[k + 1].Add(radius, tr);
            grid[k + Width].Add(radius, bl);
            grid[k + Width + 1].Add(radius, br);
            if (colors is null || sample.Color == 0) continue;
            uint rgb = sample.Color;
            var color = new Vector4((rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255, 1);
            colors[k] += tl * color;
            colors[k + 1] += tr * color;
            colors[k + Width] += bl * color;
            colors[k + Width + 1] += br * color;
        }
        return grid;
    }

    private readonly record struct Vote(float R, float Weight, int Frame);

    private static (float Radius, float Spread, int Frames, int Views) Fuse(
        int k, RegisteredFrame[] frames, Accumulator[][] grids, Vector4[][]? colors, Vector4[]? result)
    {
        Span<Vote> votes = stackalloc Vote[frames.Length];
        int n = 0;
        for (int j = 0; j < grids.Length; j++)
        {
            if (grids[j] is null)
                continue;
            var g = grids[j];
            if (g[k].Mass < .08f)
                continue;
            float radius = g[k].Sum / g[k].Mass;
            Vector3 p = Position(U(k), Y(k), radius);
            Vector3 Neighbor(int id) => Position(U(id), Y(id), g[id].Mass > .08f ? g[id].Sum / g[id].Mass : radius);
            var normal = Vector3.Cross(Neighbor(k + 1) - Neighbor(k - 1), Neighbor(k + Width) - Neighbor(k - Width));
            float cosine = Vector3.Dot(Vector3.Normalize(normal), Vector3.Normalize(frames[j].Camera - p));
            if (!(cosine > .04f))
                continue;
            float weight = MathF.Min(1, g[k].Mass) * cosine * cosine;
            int index = n++;
            while (index > 0 && votes[index - 1].R > radius)
            {
                votes[index] = votes[index - 1];
                index--;
            }
            votes[index] = new(radius, weight, j);
        }
        if (n < 2)
            return default;
        float total = 0;
        foreach (var v in votes[..n])
            total += v.Weight;
        float remaining = total / 2, median = 0;
        foreach (var v in votes[..n])
            if ((remaining -= v.Weight) <= 0)
            { median = v.R; break; }
        float sum = 0, mass = 0, scatter = 0;
        int support = 0, views = 0;
        Vector4 rgb = default;
        foreach (var v in votes[..n])
        {
            float d = v.R - median;
            if (Math.Abs(d) >= 4)
                continue;
            float w = v.Weight * MathF.Pow(1 - d * d / 16, 2);
            sum += w * d;
            mass += w;
            scatter += w * d * d;
            support++;
            views |= 1 << (frames[v.Frame].Index / FaceModel.PerView);
            // Normalize per frame before blending so a dense view cannot
            // dominate. A colorless depth return contributes no black pixels.
            if (colors is not null)
                rgb += colors[v.Frame][k] * (w / grids[v.Frame][k].Mass);
        }
        if (support < 2 || mass < .012f)
            return default;
        if (result is not null && rgb.W > 0) result[k] = rgb / rgb.W;
        float offset = sum / mass;
        return (median + offset, MathF.Sqrt(Math.Max(0, scatter / mass - offset * offset)), support, views);
    }

    internal static HeadSurface Build(RegisteredFrame[] frames, bool captureColor = false)
    {
        var fusion = new Fusion(frames.Length, captureColor);
        fusion.Append(frames, default);
        return fusion.Surface();
    }

    // Cache one raster per corrected frame. Preview snapshots own their vertex
    // and color arrays, so the renderer never reads a mesh being modified.
    internal sealed class Fusion(int capacity, bool captureColor)
    {
        private readonly RegisteredFrame[] frames = new RegisteredFrame[capacity];
        private readonly Accumulator[][] grids = new Accumulator[capacity][];
        private readonly Vector4[][]? colors = captureColor ? new Vector4[capacity][] : null;
        private int count;
        internal LidPatch? Lids { get; set; }

        internal void Append(RegisteredFrame[] burst, CancellationToken token)
        {
            Parallel.For(0, burst.Length, new ParallelOptions { CancellationToken = token }, i =>
            {
                int j = count + i;
                frames[j] = burst[i];
                if (!burst[i].Fit.Accepted) return;
                if (colors is not null) colors[j] = new Vector4[Count];
                grids[j] = Raster(burst[i], colors?[j]);
            });
            count += burst.Length;
        }

        internal HeadSurface Surface(bool draft = false, CancellationToken token = default)
        {
            var anchor = frames[0].Frame;
            var mesh = new HeadSurface
            {
                EyeHalfSpan = Vector3.Distance(anchor.LeftEye, anchor.RightEye) / 2,
                Colors = captureColor ? new Vector4[Count] : null
            };
            mesh.Reconstruct(frames, grids, colors, draft, token, Lids);
            return mesh;
        }
    }

    private void Reconstruct(RegisteredFrame[] frames, Accumulator[][] grids, Vector4[][]? colors,
        bool draft, CancellationToken token, LidPatch? lids)
    {
        var raw = new float[Count];
        for (int y = Bottom + 1; y < Top; y++)
        {
            token.ThrowIfCancellationRequested();
            for (int u = 1 - Half; u < Half; u++)
            {
                int k = Id(u, y);
                var v = Fuse(k, frames, grids, colors, Colors);
                if (v.Frames == 0) continue;
                raw[k] = v.Radius;
                Nodes[k] = new(Position(u, y, v.Radius), default, v.Frames, v.Views, v.Spread, 0);
            }
        }
        if (!draft) Fair(raw);
        token.ThrowIfCancellationRequested();
        if (lids is not null)
        {
            leftDepth = lids.CenterDepth(EyeHalfSpan);
            rightDepth = lids.CenterDepth(-EyeHalfSpan);
            lids.Apply(this);
        }
        Triangulate();
        if (!draft) Denoise();
        if (frames.Length == FaceModel.PerView * FaceModel.OpenViews && colors is not null)
            EyeColor(colors);
    }

    // Choose one exposure for both eyes. Rank the chin-up frames by coverage
    // of the less visible eye. The geometry still uses every accepted view.
    private void EyeColor(Vector4[][] colors)
    {
        const float reach = 12 + 5; // eyeball radius plus the surrounding skin, mm
        var eyes = Active.Where(k => EyeDistance(Nodes[k].Point) <= reach).ToArray();
        int best = -1, score = -1;
        for (int j = 0; j < FaceModel.PerView; j++)
        {
            if (colors[j] is not { } pixels) continue;
            int left = 0, right = 0;
            foreach (int k in eyes)
                if (pixels[k].W > 0)
                {
                    if (Nodes[k].Point.X > 0) left++;
                    else right++;
                }
            int coverage = Math.Min(left, right) * Count + left + right;
            if (coverage > score) (best, score) = (j, coverage);
        }
        foreach (int k in eyes)
        {
            var color = best >= 0 ? colors[best][k] : default;
            Colors![k] = color.W > 0 ? color / color.W : default;
        }
    }

    internal float EyeDistance(Vector3 p) =>
        Vector3.Distance(p, EyeCenter(p.X > 0 ? 1 : -1));

    // Opposing pairs cancel the slope of a planar patch. Reject large second
    // differences across creases, and never synthesize an unobserved cell.
    private void Fair(float[] raw)
    {
        ReadOnlySpan<int> steps = [1, Width, Width - 1, Width + 1];
        var current = (float[])raw.Clone();
        var next = new float[Count];
        for (int pass = 0; pass < 3; pass++)
        {
            for (int k = Width + 1; k < Count - Width - 1; k++)
            {
                if (raw[k] == 0)
                    continue;
                float sum = 0, mass = 0;
                foreach (int d in steps)
                {
                    float a = current[k - d], b = current[k + d];
                    if (a == 0 || b == 0 || Math.Abs(a - b) > 9)
                        continue;
                    float bend = (a + b) / 2 - current[k];
                    float w = 1 / (1 + bend * bend);
                    sum += w * bend;
                    mass += w;
                }
                next[k] = current[k] + .74f * sum / (mass + .4f);
            }
            (next, current) = (current, next);
        }
        for (int k = 0; k < Count; k++)
            if (raw[k] > 0)
                Nodes[k] = Nodes[k] with { Point = Position(U(k), Y(k), current[k]), Smoothing = current[k] - raw[k] };
    }

    // Bilateral normal displacement in physical space. Chart samples are
    // denser on the nasal walls, so a fixed grid kernel alone leaves streaks.
    private void Denoise()
    {
        // Use the neighbourhood's measured scatter to control displacement.
        // A single low-scatter cell at a depth edge need not be trustworthy.
        var strength = new float[Count];
        foreach (int k in Active)
        {
            float sum = 0;
            int samples = 0;
            for (int y = Math.Max(Bottom, Y(k) - 2); y <= Math.Min(Top, Y(k) + 2); y++)
                for (int u = Math.Max(-Half, U(k) - 2); u <= Math.Min(Half, U(k) + 2); u++)
                {
                    var q = Nodes[Id(u, y)];
                    if (q.Frames == 0) continue;
                    sum += Math.Min(1, q.Spread);
                    samples++;
                }
            strength[k] = Math.Clamp(2 * (sum / samples - .12f), .22f, .82f);
        }
        for (int pass = 0; pass < 3; pass++)
        {
            var points = new Vector3[Count];
            Parallel.ForEach(Active, k =>
            {
                var node = Nodes[k];
                float sum = 0, mass = 0;
                for (int y = Math.Max(Bottom, Y(k) - 4); y <= Math.Min(Top, Y(k) + 4); y++)
                    for (int u = Math.Max(-Half, U(k) - 7); u <= Math.Min(Half, U(k) + 7); u++)
                    {
                        var q = Nodes[Id(u, y)];
                        if (q.Frames == 0)
                            continue;
                        var d = q.Point - node.Point;
                        float dist = d.LengthSquared();
                        if (dist > 14)
                            continue;
                        float h = Vector3.Dot(d, node.Normal);
                        float w = MathF.Exp(-dist / 4.5f - h * h) * Math.Max(0, Vector3.Dot(q.Normal, node.Normal));
                        sum += h * w;
                        mass += w;
                    }
                points[k] = node.Point + Math.Clamp(strength[k] * sum / mass, -.2f, .2f) * node.Normal;
            });
            var normals = new Vector3[Count];
            foreach (var (a, b, c) in Faces)
            {
                var n = Vector3.Cross(points[b] - points[a], points[c] - points[a]);
                normals[a] += n;
                normals[b] += n;
                normals[c] += n;
            }
            foreach (int k in Active)
            {
                var v = Nodes[k];
                Nodes[k] = v with
                {
                    Point = points[k],
                    Normal = Vector3.Normalize(normals[k]),
                    Smoothing = Math.Abs(v.Smoothing) + Vector3.Distance(v.Point, points[k])
                };
            }
        }
    }

    private void Triangulate()
    {
        var candidates = new List<Triangle>();
        int[] parents = Enumerable.Range(0, Count).ToArray();
        int Root(int a)
        {
            while (parents[a] != a)
                a = parents[a] = parents[parents[a]];
            return a;
        }
        float Length(int a, int b) => Nodes[a].Frames == 0 || Nodes[b].Frames == 0
            ? float.PositiveInfinity : Vector3.DistanceSquared(Nodes[a].Point, Nodes[b].Point);
        void Add(int a, int b, int c)
        {
            if (Length(a, b) > 16 || Length(b, c) > 16 || Length(c, a) > 16)
                return;
            candidates.Add(new(a, b, c));
            parents[Root(b)] = Root(a);
            parents[Root(c)] = Root(a);
        }
        for (int k = 0; k < Count - Width - 1; k++)
        {
            int b = k + 1, c = k + Width, d = c + 1;
            if (Length(k, d) < Length(b, c))
            { Add(k, b, d); Add(k, d, c); }
            else
            { Add(k, b, c); Add(b, d, c); }
        }
        // Exclude floating returns from the room and isolated speckle.
        int main = candidates.GroupBy(t => Root(t.A)).MaxBy(g => g.Count())?.Key ?? -1;
        candidates.RemoveAll(t => Root(t.A) != main);
        // A missing corner can leave disconnected triangle fans sharing just
        // one vertex. Remove these pinches before normal averaging or inversion.
        var balance = new int[Count];
        var used = new HashSet<(int, int)>();
        void Edge(int a, int b)
        {
            if (used.Remove((b, a)))
            { balance[a]--; balance[b]--; }
            else
            { used.Add((a, b)); balance[a]++; balance[b]++; }
        }
        while (true)
        {
            Array.Clear(balance);
            used.Clear();
            foreach (var (a, b, c) in candidates)
            {
                Edge(a, b);
                Edge(b, c);
                Edge(c, a);
            }
            if (candidates.RemoveAll(t => balance[t.A] > 2 || balance[t.B] > 2 || balance[t.C] > 2) == 0)
                break;
        }
        // Trimming can strand tiny islands.
        for (int i = 0; i < parents.Length; i++)
            parents[i] = i;
        foreach (var (a, b, c) in candidates)
        {
            parents[Root(b)] = Root(a);
            parents[Root(c)] = Root(a);
        }
        main = candidates.GroupBy(t => Root(t.A)).MaxBy(g => g.Count())?.Key ?? -1;
        var normals = new Vector3[Count];
        foreach (var t in candidates)
        {
            if (Root(t.A) != main)
                continue;
            Faces.Add(t);
            var a = Nodes[t.A].Point;
            var n = Vector3.Cross(Nodes[t.B].Point - a, Nodes[t.C].Point - a);
            normals[t.A] += n;
            normals[t.B] += n;
            normals[t.C] += n;
        }
        for (int k = 0; k < Count; k++)
            Nodes[k] = normals[k] == default ? default : Nodes[k] with { Normal = Vector3.Normalize(normals[k]) };
        Active = Enumerable.Range(0, Count).Where(k => Nodes[k].Frames > 0).ToArray();
    }
}
