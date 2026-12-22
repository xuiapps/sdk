using System.Numerics;
using Xui.Apps.DemoApp.Pages.FaceModels;
using static Xui.Apps.DemoApp.Pages.FaceModels.HeadSurface;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>Open face contact surface, in millimeters, with two eye holes.</summary>
internal sealed class ContactMesh
{
    internal Vector3[] Points { get; }
    internal Vector3[] Normals { get; }
    internal List<Triangle> Faces { get; }
    internal int Estimated { get; }
    private readonly List<int>[] neighbors;

    internal ContactMesh(SurfaceProfile skin, MaskTrim trim, CancellationToken token = default)
    {
        var grid = new MaskGrid(trim);
        Faces = grid.Faces;
        Points = new Vector3[grid.UV.Count];
        Normals = new Vector3[Points.Length];
        neighbors = new List<int>[Points.Length];
        var missing = new List<int>();
        for (int i = 0; i < Points.Length; i++)
        {
            if ((i & 255) == 0) token.ThrowIfCancellationRequested();
            neighbors[i] = new(6);
            var p = MaskGrid.Wrap(grid.UV[i]);
            if (skin.Snap(p) is { } hit) Points[i] = hit;
            else missing.Add(i);
        }
        foreach (var (a, b, c) in Faces)
        {
            neighbors[a].Add(b);
            neighbors[b].Add(c);
            neighbors[c].Add(a);
        }
        foreach (var (a, b) in grid.Rim) neighbors[b].Add(a);
        // A stray depth return on the lip of a hole can bias the entire
        // interpolated patch. Fit from one grid interval farther out,
        // keeping measured points on the three control curves fixed.
        var collar = missing.SelectMany(i => neighbors[i]).Distinct()
            .Where(i => Points[i] != default && !grid.RimWidth.ContainsKey(i)).ToArray();
        foreach (int i in collar) Points[i] = default;
        missing.AddRange(collar);
        Estimated = missing.Count;
        InterpolateGaps(missing, grid);
        var next = new Vector3[Points.Length];
        // Keep the perimeter fixed. Remove the normal component of the
        // relaxation step before returning to the measured surface.
        for (int pass = 0; pass < 3; pass++)
        {
            UpdateNormals();
            for (int i = 0; i < Points.Length; i++)
            {
                if ((i & 255) == 0) token.ThrowIfCancellationRequested();
                var p = Points[i];
                next[i] = p;
                if (grid.RimWidth.ContainsKey(i)) continue;
                var delta = Mean(i) - p;
                var tangent = delta - Normals[i] * Vector3.Dot(delta, Normals[i]);
                var q = p + .4f * tangent;
                if (skin.Snap(q) is { } hit && Vector3.DistanceSquared(hit, p) < 1)
                    next[i] = hit;
            }
            next.CopyTo(Points, 0);
        }
        // Treat each boundary as a closed chain during smoothing. Mixing
        // in one-sided interior neighbors would shrink the entire rim.
        var following = grid.Rim.ToDictionary(e => e.A, e => e.B);
        var previous = grid.Rim.ToDictionary(e => e.B, e => e.A);
        void Smooth(int passes, float weight)
        {
            for (int pass = 0; pass < passes; pass++)
            {
                for (int i = 0; i < Points.Length; i++)
                {
                    var mean = following.TryGetValue(i, out int j)
                        ? .5f * (Points[j] + Points[previous[i]]) : Mean(i);
                    next[i] = Vector3.Lerp(Points[i], mean, weight);
                }
                next.CopyTo(Points, 0);
            }
        }
        Smooth(9, .45f);
        UpdateNormals();
        // Tiny triangles at the cut have noisy normals. Fit the offset
        // direction over the adjacent triangles before lifting the edge.
        for (int pass = 0; pass < 3; pass++)
        {
            for (int i = 0; i < Points.Length; i++)
            {
                var n = Normals[i];
                foreach (int j in neighbors[i]) n += Normals[j];
                next[i] = n.LengthSquared() > 1e-8f ? Vector3.Normalize(n) : Normals[i];
            }
            next.CopyTo(Normals, 0);
        }
        RoundEdges(grid);
        Smooth(2, .22f);
        UpdateNormals();
    }

    private Vector3 Mean(int i)
    {
        Vector3 sum = default;
        foreach (int j in neighbors[i]) sum += Points[j];
        return sum / neighbors[i].Count;
    }

    private void InterpolateGaps(List<int> missing, MaskGrid grid)
    {
        if (missing.Count == 0) return;
        // Only the designed sheet spans unobserved areas. Interpolate radius
        // between measured neighbors and leave the underlying scan untouched.
        var radius = new float[Points.Length];
        for (int i = 0; i < Points.Length; i++)
            if (Points[i] != default) radius[i] = Chart(Points[i]).Radius;
        for (int pass = 0; pass < 200; pass++)
        foreach (int i in missing)
        {
            float sum = 0;
            int n = 0;
            foreach (int j in neighbors[i])
                if (radius[j] > 0) { sum += radius[j]; n++; }
            if (n > 0) radius[i] = sum / n;
        }
        foreach (int i in missing)
        {
            if (radius[i] <= 0) throw new InvalidDataException("Too little depth coverage for the mask.");
            Points[i] = MaskGrid.Wrap(grid.UV[i], radius[i]);
        }
    }

    private void UpdateNormals()
    {
        Array.Clear(Normals);
        foreach (var (a, b, c) in Faces)
        {
            var n = Vector3.Cross(Points[b] - Points[a], Points[c] - Points[a]);
            Normals[a] += n;
            Normals[b] += n;
            Normals[c] += n;
        }
        for (int i = 0; i < Normals.Length; i++)
            Normals[i] = Normals[i].LengthSquared() > 1e-12f ? Vector3.Normalize(Normals[i]) : Vector3.UnitZ;
    }

    // In a section perpendicular to the rim, the quadratic runs from
    // (width, 0) through control (0, 0) to (0, width/2). Evaluate its
    // height at each vertex's distance to the closest 3D boundary segment.
    private void RoundEdges(MaskGrid grid)
    {
        var lift = new float[Points.Length];
        var cells = new Dictionary<(int, int, int), List<int>>();
        static (int, int, int) Cell(Vector3 p) =>
            ((int)MathF.Floor(p.X / 5), (int)MathF.Floor(p.Y / 5), (int)MathF.Floor(p.Z / 5));
        for (int i = 0; i < Points.Length; i++)
        {
            var key = Cell(Points[i]);
            if (!cells.TryGetValue(key, out var group)) cells[key] = group = [];
            group.Add(i);
        }
        foreach (var (a, b) in grid.Rim)
        {
            var p = Points[a];
            var d = Points[b] - p;
            var (x0, y0, z0) = Cell(Vector3.Min(p, Points[b]));
            var (x1, y1, z1) = Cell(Vector3.Max(p, Points[b]));
            for (int x = x0 - 1; x <= x1 + 1; x++)
            for (int y = y0 - 1; y <= y1 + 1; y++)
            for (int z = z0 - 1; z <= z1 + 1; z++)
            {
                if (!cells.TryGetValue((x, y, z), out var group)) continue;
                foreach (int i in group)
                {
                    float t = Math.Clamp(Vector3.Dot(Points[i] - p, d) / Math.Max(1e-10f, d.LengthSquared()), 0, 1);
                    float r = float.Lerp(grid.RimWidth[a], grid.RimWidth[b], t);
                    float distance = Vector3.Distance(Points[i], p + t * d);
                    if (distance >= r) continue;
                    float u = 1 - MathF.Sqrt(distance / r);
                    lift[i] = Math.Max(lift[i], .5f * r * u * u);
                }
            }
        }
        for (int i = 0; i < Points.Length; i++) Points[i] += lift[i] * Normals[i];
    }
}
