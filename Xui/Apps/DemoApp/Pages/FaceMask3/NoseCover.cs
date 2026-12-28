using System.Numerics;
using Xui.Apps.DemoApp.Pages.FaceModels;
using Xui.Apps.DemoApp.Pages.FaceScan;
using static Xui.Apps.DemoApp.Pages.FaceModels.HeadSurface;
using static Xui.Apps.DemoApp.Pages.FaceModels.SurfaceRaster;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>Open-bottom continuation of the fitted cheek boundary, in head-local mm.</summary>
internal sealed class NoseCover
{
    private const int QuadStrips = 2;
    private const int Bands = MaskBands.CheekRow - QuadStrips;
    internal Vector3[] Points { get; }
    internal Vector3[] Normals { get; }
    internal List<Triangle> Faces { get; } = [];
    internal List<Edges> Outlines { get; } = [];
    internal int[] Center { get; } = new int[Bands + 1];
    internal int TipRow { get; }
    internal Dictionary<int, int[][]> Columns { get; } = [];

    internal NoseCover(TempleMesh mask, MaskContours plan)
    {
        const int cheek = MaskBands.CheekRow;
        Vector3 Edge(int side, int i) => mask.Points[mask.Perimeter[side][i]];
        var root = Edge(1, 0);
        var tip = plan.Profile.Marks["NoseTip"].Point;
        var hemY = Math.Min(tip.Y - 4, (Edge(-1, cheek).Y + Edge(1, cheek).Y) / 2);
        var end = new Vector3(tip.X, hemY, tip.Z);
        var points = new List<Vector3>();

        int Add(Vector3 p) { points.Add(p); return points.Count - 1; }

        // Leave the seam in the measured ridge direction. The tangent at
        // the tip is vertical so the last segment never turns under the tip.
        var slope = plan.Ridge.OfType<Vector3>().MinBy(p => Math.Abs(p.Y - root.Y + 4)) - root;
        float drop = root.Y - tip.Y;
        var handle = slope.Y < -1 ? slope * (drop / (-3 * slope.Y)) : (tip - root) / 3;
        var ridge = new MaskTrim.Cubic(root, root + handle, tip + Vector3.UnitY * (drop / 3), tip);
        Center[0] = Add(root);
        // Keep the tip on the nearest row and distribute the remaining rows
        // down to the hem, even when the tip sits high above the cheeks.
        TipRow = Math.Clamp((int)MathF.Round(Bands * drop / (root.Y - hemY)), 1, Bands - 1);
        for (int i = 1; i < TipRow; i++)
        {
            var p = ridge.Split(i / (float)TipRow).Left.D;
            if (plan.Profile.Snap(p) is { } skin) p.Z = Math.Max(p.Z, skin.Z);
            Center[i] = Add(p);
        }
        Center[TipRow] = Add(tip);
        for (int i = TipRow + 1; i < Bands; i++)
            Center[i] = Add(Vector3.Lerp(tip, end, (i - TipRow) / (float)(Bands - TipRow)));
        Center[^1] = Add(end);

        foreach (int side in new[] { -1, 1 })
        {
            var seam = new int[cheek + 1];
            seam[0] = Center[0];
            for (int i = 1; i <= cheek; i++) seam[i] = Add(Edge(side, i));
            var corner = points[seam[cheek]];
            // Matched sideways handles across the center. Leave each cheek
            // along the local horizontal section through the scan.
            var inward = -side * Vector3.UnitX;
            var tangent = plan.Profile.Snap(corner + 4 * inward) ?? corner + 4 * inward;
            var lower = new MaskTrim.Cubic(end, end - 14 * inward,
                corner + 2 * (tangent - corner), corner);

            void Face(int a, int b, int c, bool quad = false)
            {
                Faces.Add(side > 0 ? new(a, b, c) : new(c, b, a));
                Outlines.Add(quad ? Edges.Quad : Edges.Quad | Edges.CA);
            }

            // Run columns from the original mask to the open hem. Keep the
            // two columns next to the ridge as quads. Each shorter column
            // ends a row of triangles as the seam descends to the cheek.
            var columns = Columns[side] = new int[cheek + 1][];
            columns[0] = Center;
            columns[cheek] = [seam[cheek]];
            for (int j = 1; j < cheek; j++)
            {
                int count = Math.Min(cheek - j, Bands);
                var column = columns[j] = new int[count + 1];
                column[0] = seam[j];
                // Reserve a longer final segment at the cheek, where the
                // fitted seam is almost horizontal and the fan tapers out.
                var hem = lower.Split(j / (cheek + .5f)).Left.D;
                column[^1] = Add(hem);
                // Ease the horizontal travel out to a vertical tangent at the hem.
                var top = points[seam[j]];
                for (int k = 1; k < count; k++)
                {
                    float t = k / (float)count;
                    var point = Vector3.Lerp(top, hem, t * (2 - t));
                    column[k] = Add(point with { Y = float.Lerp(top.Y, hem.Y, t) });
                }
            }

            // Each cheek-side vertex points into the next column. Fill
            // the gaps between those triangles, then continue as quads.
            for (int j = cheek; j > 0; j--)
            {
                var inner = columns[j - 1];
                var outer = columns[j];
                if (j > QuadStrips)
                {
                    for (int k = 0; k < outer.Length; k++)
                    {
                        Face(inner[k], inner[k + 1], outer[k]);
                        if (k > 0) Face(outer[k], outer[k - 1], inner[k]);
                    }
                }
                else
                {
                    for (int k = 1; k < outer.Length; k++)
                    {
                        Face(inner[k - 1], inner[k], outer[k], true);
                        Face(outer[k], outer[k - 1], inner[k - 1], true);
                    }
                }
            }
        }

        Points = points.ToArray();
        Normals = new Vector3[Points.Length];
    }

    // Signed displacement beyond the clearance plane, before flattening.
    // Keep the fitted snapshot intact for replay and for changing the screen.
    internal float[]? Overrun { get; }
    internal float Shortfall => Overrun?.Max() ?? 0;

    private const float Wall = 1;
    internal int SuggestedDistance(LensPlane plane)
    {
        float depth = Points.Max(p => Vector3.Dot(p - plane.Origin, plane.Normal));
        return 5 * (int)MathF.Ceiling((depth + Wall) / 5);
    }

    internal NoseCover ForDisplay(TempleMesh mask, LensPlane plane, int distance = ScreenGuide.DefaultDistance)
    {
        if (Overrun != null) return this;
        var excess = Points.Select(p => Vector3.Dot(p - plane.Origin, plane.Normal)
            - (distance - Wall)).ToArray();
        return excess.Max() > .0001f ? new(this, mask, excess, plane.Normal) : this;
    }

    private NoseCover(NoseCover source, TempleMesh mask, float[]? excess = null, Vector3 forward = default)
    {
        Points = source.Points.ToArray();
        Overrun = excess;
        if (excess != null)
            for (int i = 0; i < Points.Length; i++)
                if (excess[i] > 0) Points[i] -= excess[i] * forward;
        Faces = source.Faces;
        Outlines = source.Outlines;
        Center = source.Center;
        TipRow = source.TipRow;
        Columns = source.Columns;
        Normals = new Vector3[Points.Length];
        foreach (var (a, b, c) in Faces)
        {
            var n = Vector3.Cross(Points[b] - Points[a], Points[c] - Points[a]);
            Normals[a] += n;
            Normals[b] += n;
            Normals[c] += n;
        }
        for (int i = 0; i < Normals.Length; i++)
            Normals[i] = Normals[i].LengthSquared() > 1e-8f ? Vector3.Normalize(Normals[i]) : Vector3.UnitZ;

        foreach (var (side, wing) in Columns)
        for (int j = 0; j < wing.Length; j++)
            Normals[wing[j][0]] = mask.Normals[mask.Perimeter[side][j]];
    }

    internal NoseCover Snapshot(TempleMesh mask) => new(this, mask);

    // Keep the triangle fan and the two quad strips in the same solve.
    // The mask owns their shared boundary. Each wing has its own projection
    // so a sample on the steep side cannot snap across the bridge.
    internal sealed class Solver
    {
        private readonly NoseCover cover;
        private readonly SurfaceProfile face;
        private readonly TempleMesh mask;
        private readonly Vector3 tip;
        private readonly List<int>[] neighbors;
        private readonly List<Triangle>[] incident;
        private readonly Vector3[] next, seed;
        private readonly float[] push;
        private readonly bool[] free;

        internal Solver(NoseCover cover, TempleMesh mask, SurfaceProfile face)
        {
            this.cover = cover;
            this.mask = mask;
            this.face = face;
            tip = cover.Points[cover.Center[cover.TipRow]];
            neighbors = cover.Points.Select(_ => new List<int>(6)).ToArray();
            incident = cover.Points.Select(_ => new List<Triangle>(6)).ToArray();
            seed = cover.Points.ToArray();
            next = new Vector3[neighbors.Length];
            push = new float[neighbors.Length];
            free = new bool[neighbors.Length];
            foreach (var wing in cover.Columns.Values)
            for (int j = 1; j < wing.Length - 1; j++)
            for (int k = 1; k < wing[j].Length; k++)
                free[wing[j][k]] = true;
            for (int i = 0; i < cover.Faces.Count; i++)
            {
                var triangle = cover.Faces[i];
                var (a, b, c) = triangle;
                incident[a].Add(triangle); incident[b].Add(triangle); incident[c].Add(triangle);
                Link(a, b); Link(b, c);
                if (cover.Outlines[i] != Edges.Quad) Link(c, a);
            }

            void Link(int a, int b)
            {
                if (!neighbors[a].Contains(b)) neighbors[a].Add(b);
                if (!neighbors[b].Contains(a)) neighbors[b].Add(a);
            }
        }

        internal void Advance(Vector3[] boundary, bool fitting = false, bool smooth = false)
        {
            var p = cover.Points;
            var center = cover.Center;
            p[center[0]] = boundary[mask.Perimeter[1][0]];
            for (int k = 1; k < cover.TipRow; k++)
            {
                int i = center[k];
                var q = (p[center[k - 1]] + p[center[k + 1]]) / 2;
                p[i] = Vector3.Lerp(p[i], q, .25f);
                if (fitting && face.Snap(p[i]) is { } hit)
                    p[i] = Vector3.Lerp(p[i], hit, .75f);
            }

            foreach (var (side, wing) in cover.Columns)
            {
                var ray = new Vector3(.6f * side, 0, .8f);
                var across = new Vector3(.8f * side, 0, -.6f);
                for (int j = 1; j < wing.Length; j++)
                    p[wing[j][0]] = boundary[mask.Perimeter[side][j]];

                var hem = p[center[^1]];
                float span = Vector3.Dot(p[wing[^1][0]] - hem, across);
                for (int j = 1; j < wing.Length - 1; j++)
                {
                    var column = wing[j];
                    var top = p[column[0]];
                    float t = j / (float)(wing.Length - 1);
                    // Concentrate columns at the curved tip, leaving more
                    // space along the flatter cheek. Preserve this spacing
                    // in the oblique projection as depth changes.
                    float u = span * t * (1 - .55f * (1 - t) * (1 - t));
                    for (int k = 1; k < column.Length; k++)
                    {
                        int i = column[k];
                        float v = k / (float)(column.Length - 1);
                        var guide = Vector3.Lerp(top, hem + u * across, v * (2 - v));
                        guide.Y = float.Lerp(top.Y, hem.Y, v);
                        var mean = Vector3.Zero;
                        if (k == column.Length - 1)
                        {
                            mean = (p[wing[j - 1][^1]] + p[wing[j + 1][^1]]) / 2;
                            mean.Y = hem.Y;
                        }
                        else
                        {
                            foreach (int n in neighbors[i]) mean += p[n];
                            mean /= neighbors[i].Count;
                            var vertical = (p[column[k - 1]] + p[column[k + 1]]) / 2;
                            mean = Vector3.Lerp(mean, vertical, .5f);
                        }
                        // A loose guide prevents Laplacian shrinkage and
                        // uneven valence from pulling the quad strips apart.
                        var q = Vector3.Lerp(p[i], mean, smooth ? .4f : .22f);
                        q += across * (.28f * Vector3.Dot(guide - q, across));
                        q.Y = float.Lerp(q.Y, guide.Y, .18f);
                        if (fitting && Depth(q, ray) is { } shift)
                            q += ray * Math.Clamp(shift * (smooth ? .9f : .55f), -1.2f, 1.2f);
                        else if (!fitting)
                            q += ray * (.18f * Vector3.Dot(seed[i] - q, ray));
                        next[i] = q;
                    }
                }

                for (int j = 1; j < wing.Length - 1; j++)
                {
                    var column = wing[j];
                    for (int k = 1; k < column.Length; k++)
                    {
                        int i = column[k];
                        var q = next[i];
                        if (k < column.Length - 1)
                            q.Y = Math.Min(p[column[k - 1]].Y - .05f, Math.Max(q.Y, p[column[k + 1]].Y + .05f));
                        var old = p[i];
                        for (int attempt = 0; attempt < 6; attempt++)
                        {
                            p[i] = q;
                            if (Valid(i, ray)) break;
                            p[i] = old;
                            q = (old + q) / 2;
                        }
                    }
                }
                if (smooth) ClearChords(wing, ray);
            }
        }

        private bool Valid(int i, Vector3 ray)
        {
            var p = cover.Points;
            foreach (var (a, b, c) in incident[i])
                if (Vector3.Dot(Vector3.Cross(p[b] - p[a], p[c] - p[a]), ray) < .1f) return false;
            return true;
        }

        // A signed residual pulls a floating patch back onto the scan as
        // well as pushing a buried patch out. Carry the tip section down
        // only below the tip, leaving the airway open.
        private float? Depth(Vector3 p, Vector3 ray)
        {
            float? shift = null;
            void Sample(Vector3 q)
            {
                if (face.ProjectAlong(q, ray) is not { } hit) return;
                float d = Vector3.Dot(hit - q, ray);
                if (Math.Abs(d) < 20 && (!shift.HasValue || d > shift)) shift = d;
            }
            Sample(p);
            if (p.Y < tip.Y)
            {
                // Fade the vertical extension out at the wings of the nose.
                float amount = Math.Clamp((17 - Math.Abs(p.X - tip.X)) / 6, 0, 1);
                if (amount > 0) Sample(p with { Y = float.Lerp(p.Y, tip.Y, amount) });
            }
            return shift;
        }

        private void ClearChords(int[][] wing, Vector3 ray)
        {
            var p = cover.Points;
            Array.Clear(push);
            void Check(int a, int b, int c = -1)
            {
                int count = (free[a] ? 1 : 0) + (free[b] ? 1 : 0) + (c >= 0 && free[c] ? 1 : 0);
                if (count == 0) return;
                var mid = c < 0 ? (p[a] + p[b]) / 2 : (p[a] + p[b] + p[c]) / 3;
                float lift = ((Depth(mid, ray) ?? 0) - .1f) * (c < 0 ? 2 : 3) / count;
                if (lift <= 0) return;
                push[a] = Math.Max(push[a], lift);
                push[b] = Math.Max(push[b], lift);
                if (c >= 0) push[c] = Math.Max(push[c], lift);
            }
            int half = cover.Faces.Count / 2;
            int first = ray.X < 0 ? 0 : half;
            for (int i = first; i < first + half; i++)
            {
                var (a, b, c) = cover.Faces[i];
                if (a < b) Check(a, b);
                if (b < c) Check(b, c);
                if (c < a) Check(c, a);
                Check(a, b, c);
            }
            // Only the open hem has movable edges with no opposite triangle.
            for (int j = 1; j < wing.Length; j++) Check(wing[j - 1][^1], wing[j][^1]);
            for (int j = 1; j < wing.Length - 1; j++)
            for (int k = 1; k < wing[j].Length; k++)
            {
                int i = wing[j][k];
                var previous = p[wing[j][k - 1]];
                float retreat = (previous.Z - p[i].Z) / ray.Z;
                p[i] += Math.Max(Math.Min(push[i], 2.5f), retreat) * ray;
            }
        }
    }
}
