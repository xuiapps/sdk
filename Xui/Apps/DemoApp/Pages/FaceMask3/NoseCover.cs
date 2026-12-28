using System.Numerics;
using Xui.Apps.DemoApp.Pages.FaceModels;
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

    internal NoseCover(TempleMesh mask, MaskContours plan, CancellationToken token)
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
            var direction = Vector3.Normalize(new Vector3(side * .75f, 0, 1));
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
            int first = Faces.Count;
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
            FitWing(plan.Profile, points, columns, first, direction, tip, token);
        }

        Points = points.ToArray();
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
    }

    private void FitWing(SurfaceProfile profile, List<Vector3> points, int[][] columns,
        int first, Vector3 direction, Vector3 tip, CancellationToken token)
    {
        // Front rays can jump across a steep nose. Work in a separate
        // oblique projection on each side. Below the tip carry the deepest
        // section down vertically rather than curling under the nostrils.
        float Lift(Vector3 p)
        {
            float lift = float.NegativeInfinity;
            void Sample(Vector3 q)
            {
                if (profile.ProjectAlong(q, direction) is { } hit)
                    lift = Math.Max(lift, Vector3.Dot(hit - q, direction));
            }
            Sample(p);
            for (float y = tip.Y + 6; y > p.Y; y--) Sample(p with { Y = y });
            return lift;
        }

        var moves = new bool[points.Count];
        var interior = new List<int>();
        for (int j = 1; j < columns.Length - 1; j++)
        {
            var column = columns[j];
            for (int k = 1; k < column.Length; k++)
            {
                int i = column[k];
                moves[i] = true;
                // The cheek-to-hem lines define the minimum support.
                // Pulling the last free row back onto skin kinks the hem.
                float lift = Math.Max(0, Lift(points[i]));
                if (k == column.Length - 1) lift = Math.Min(lift, 3);
                else interior.Add(i);
                points[i] += lift * direction;
            }
        }

        var adjacent = points.Select(_ => new HashSet<int>()).ToArray();
        for (int i = first; i < Faces.Count; i++)
        {
            var (a, b, c) = Faces[i];
            adjacent[a].Add(b);
            adjacent[b].Add(a); adjacent[b].Add(c);
            adjacent[c].Add(b);
            if (Outlines[i] != Edges.Quad)
            {
                adjacent[a].Add(c);
                adjacent[c].Add(a);
            }
        }
        var seed = points.ToArray();
        var next = new Vector3[points.Count];
        for (int pass = 0; pass < 6; pass++)
        {
            token.ThrowIfCancellationRequested();
            foreach (int i in interior)
            {
                var mean = Vector3.Zero;
                foreach (int j in adjacent[i]) mean += points[j];
                mean /= adjacent[i].Count;
                var p = Vector3.Lerp(seed[i], mean, .35f);
                next[i] = p + Math.Max(0, Lift(p)) * direction;
            }
            foreach (int i in interior) points[i] = next[i];
        }

        // A chord across a convex section can dip behind the skin even
        // when both ends clear it. Share the correction only among free
        // vertices, preserving the original seam, ridge and measured tip.
        var push = new float[points.Count];
        void Check(int a, int b, int c = -1)
        {
            int free = (moves[a] ? 1 : 0) + (moves[b] ? 1 : 0) + (c >= 0 && moves[c] ? 1 : 0);
            if (free == 0) return;
            var p = c < 0 ? (points[a] + points[b]) / 2 : (points[a] + points[b] + points[c]) / 3;
            float lift = Lift(p) * (c < 0 ? 2 : 3) / free;
            if (lift <= 0) return;
            push[a] = Math.Max(push[a], lift);
            push[b] = Math.Max(push[b], lift);
            if (c >= 0) push[c] = Math.Max(push[c], lift);
        }
        for (int i = first; i < Faces.Count; i++)
        {
            var (a, b, c) = Faces[i];
            Check(a, b); Check(b, c); Check(c, a); Check(a, b, c);
        }
        for (int i = 0; i < points.Count; i++)
            if (moves[i]) points[i] += Math.Min(push[i], 2.5f) * direction;

        // Carry any extra clearance down the column. Moving along the same
        // projection ray preserves both the winding and the lower edge height.
        for (int j = 1; j < columns.Length - 1; j++)
        {
            var column = columns[j];
            for (int k = 1; k < column.Length; k++)
            {
                var previous = points[column[k - 1]];
                int i = column[k];
                float retreat = previous.Z - points[i].Z;
                if (retreat > 0) points[i] += direction * (retreat / direction.Z);
            }
        }
    }
}
