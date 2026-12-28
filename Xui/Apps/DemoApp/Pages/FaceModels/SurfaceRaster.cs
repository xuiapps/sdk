using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceModels;

/// <summary>Depth-buffered skin rendering shared by the device review and offline inspection.</summary>
internal sealed class SurfaceRaster
{
    private Vector3[] vertices = new Vector3[HeadSurface.Count], colors = new Vector3[HeadSurface.Count];

    internal void Draw(HeadSurface mesh, Matrix4x4 rot, Func<Vector3, Vector3> project,
        int width, int height, byte[] pixels, float[] z, float[]? distances = null, float frontier = 0)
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
            if (distances is not null)
                colors[k] = Vector3.Lerp(colors[k], new Vector3(255), Math.Clamp(1 + (distances[k] - frontier) / 7, 0, 1));
        }
        DrawTriangles(mesh.Faces, width, height, pixels, z, distances: distances, frontier: frontier);
    }

    [Flags]
    internal enum Edges : byte { None = 0, AB = 1, BC = 2, CA = 4, Quad = AB | BC }

    private Vector3[] reverse = [];

    internal void DrawSurface(Vector3[] points, Vector3[] normals, List<HeadSurface.Triangle> faces,
        Matrix4x4 rotation, Func<Vector3, Vector3> project, int width, int height, byte[] pixels, float[] z, Vector3 tint, float edgeWidth,
        float[]? skinDepth = null, bool twoSided = false, List<Edges>? outlines = null, float[]? weights = null, float[]? overrun = null, bool graphite = false)
    {
        if (vertices.Length < points.Length)
        {
            vertices = new Vector3[points.Length];
            colors = new Vector3[points.Length];
        }
        var light = Vector3.Normalize(new Vector3(-.5f, .8f, 1));
        var highlight = Vector3.Normalize(light + Vector3.UnitZ);
        if (twoSided && reverse.Length < points.Length) reverse = new Vector3[points.Length];
        Vector3 Shade(Vector3 n)
        {
            float diffuse = Math.Max(0, Vector3.Dot(n, light));
            float specular = MathF.Pow(Math.Max(0, Vector3.Dot(n, highlight)), 28);
            if (graphite)
            {
                // Matte graphite under a soft key and a grazing studio light.
                float rim = MathF.Pow(1 - Math.Clamp(n.Z, 0, 1), 3);
                float sky = .5f + .5f * n.Y;
                return tint * (.27f + .24f * sky + .62f * diffuse) +
                    new Vector3(32 * specular) + new Vector3(38, 44, 50) * rim;
            }
            return Vector3.Min(new Vector3(255), tint * (.74f + .26f * diffuse) + new Vector3(10 * specular));
        }
        for (int i = 0; i < points.Length; i++)
        {
            vertices[i] = project(points[i]);
            var n = Vector3.TransformNormal(normals[i], rotation);
            colors[i] = Shade(n);
            if (twoSided) reverse[i] = Shade(-n);
        }
        DrawTriangles(faces, width, height, pixels, z, edgeWidth, skinDepth: skinDepth, twoSided: twoSided, outlines: outlines, weights: weights, overrun: overrun);
    }

    private byte[] glassCoverage = [];

    // Accumulate opacity once per pixel. The two planar faces overlap and
    // share fan edges, so blending each triangle would leave radial seams.
    // Test against opaque geometry without writing to its depth buffer.
    internal void DrawGlass(Vector3[] points, List<HeadSurface.Triangle> caps, List<HeadSurface.Triangle> edges,
        Func<Vector3, Vector3> project, int width, int height, byte[] pixels, float[] z, bool clear = false)
    {
        if (glassCoverage.Length != z.Length) glassCoverage = new byte[z.Length];
        else Array.Clear(glassCoverage);
        for (int i = 0; i < points.Length; i++) vertices[i] = project(points[i]);
        Cover(caps, clear ? (byte)31 : (byte)54);
        Cover(edges, 175);
        for (int i = 0; i < glassCoverage.Length; i++)
        {
            if (glassCoverage[i] == 0) continue;
            // At a head-on angle the projected side wall can be subpixel.
            // Keep a narrow highlight along the visible silhouette.
            bool rim = i >= width && i < z.Length - width &&
                (glassCoverage[i - 1] == 0 || glassCoverage[i + 1] == 0 ||
                 glassCoverage[i - width] == 0 || glassCoverage[i + width] == 0);
            float alpha = rim && !clear ? .8f : glassCoverage[i] / 255f;
            int k = i * 4;
            pixels[k] = (byte)float.Lerp(pixels[k], 255, alpha);
            pixels[k + 1] = (byte)float.Lerp(pixels[k + 1], 241, alpha);
            pixels[k + 2] = (byte)float.Lerp(pixels[k + 2], clear ? 226 : 147, alpha);
        }

        // The narrow fan triangles share enormous bounding boxes. Walk
        // horizontal spans instead so the cost follows the projected area.
        void Cover(List<HeadSurface.Triangle> triangles, byte opacity)
        {
            foreach (var (i, j, k) in triangles)
            {
                var a = vertices[i];
                var b = vertices[j];
                var c = vertices[k];
                if (b.Y < a.Y) (a, b) = (b, a);
                if (c.Y < b.Y) (b, c) = (c, b);
                if (b.Y < a.Y) (a, b) = (b, a);
                int first = Math.Max(0, (int)MathF.Ceiling(a.Y));
                for (int y = first; y < c.Y && y < height; y++)
                {
                    var p = Vector3.Lerp(a, c, (y - a.Y) / (c.Y - a.Y));
                    var q = y < b.Y ? Vector3.Lerp(a, b, (y - a.Y) / (b.Y - a.Y))
                        : Vector3.Lerp(b, c, (y - b.Y) / (c.Y - b.Y));
                    if (p.X > q.X) (p, q) = (q, p);
                    for (int x = Math.Max(0, (int)MathF.Ceiling(p.X)); x < q.X && x < width; x++)
                    {
                        int id = y * width + x;
                        // Let the opaque retaining lip win a coplanar depth tie.
                        if (float.Lerp(p.Z, q.Z, (x - p.X) / (q.X - p.X)) > z[id] + .001f)
                            glassCoverage[id] = opacity;
                    }
                }
            }
        }
    }

    private void DrawTriangles(List<HeadSurface.Triangle> faces, int width, int height, byte[] pixels, float[] z,
        float edgeWidth = 0, float[]? distances = null, float frontier = 0, float[]? skinDepth = null, bool twoSided = false, List<Edges>? outlines = null, float[]? weights = null, float[]? overrun = null)
    {
        for (int f = 0; f < faces.Count; f++)
        {
            var (i, j, k) = faces[f];
            if (distances is not null && distances[i] > frontier && distances[j] > frontier && distances[k] > frontier)
                continue;
            var a = vertices[i];
            var b = vertices[j];
            var c = vertices[k];
            float det = Cross(b - a, c - a);
            if (Math.Abs(det) < 1e-5f)
                continue;
            // Both sheets wind toward the viewer in head space. Projecting
            // to screen flips Y, so visible fronts have negative signed area.
            // Select a single side per triangle. Flipping individual
            // vertex normals creates a moving crease at grazing angles.
            var shades = twoSided && det > 0 ? reverse : colors;
            bool back = det > 0 && !twoSided;
            // Marked vertices carry a white-to-blue diagnostic. Two mark
            // just their shared edge, three fill the entire triangle.
            bool marked = weights is { Length: > 0 };
            float wi = marked ? weights![i] : -1;
            float wj = marked ? weights![j] : -1;
            float wk = marked ? weights![k] : -1;
            bool fill = wi >= 0 && wj >= 0 && wk >= 0;
            // A barycentric coordinate times the corresponding altitude
            // is the screen-space distance to the opposite edge.
            // Quad halves are submitted as ABC and CDA. Their shared
            // diagonal is always CA, so only outline AB and BC.
            var edges = (!back || fill) && edgeWidth > 0 ? outlines?[f] ?? Edges.Quad : Edges.None;
            Vector3 heights = default;
            if (edges != Edges.None)
            {
                float Height(Vector3 edge) => Math.Abs(det) / new Vector2(edge.X, edge.Y).Length();
                heights = new(Height(b - a), Height(c - b), Height(a - c));
            }
            for (int y = Math.Max(0, (int)MathF.Min(a.Y, MathF.Min(b.Y, c.Y))); y <= MathF.Max(a.Y, MathF.Max(b.Y, c.Y)) && y < height; y++)
                for (int x = Math.Max(0, (int)MathF.Min(a.X, MathF.Min(b.X, c.X))); x <= MathF.Max(a.X, MathF.Max(b.X, c.X)) && x < width; x++)
                {
                    var offset = new Vector3(x, y, 0) - a;
                    float u = Cross(offset, c - a) / det, v = Cross(b - a, offset) / det, w = 1 - u - v;
                    if (Math.Min(w, Math.Min(u, v)) < -1e-5f)
                        continue;
                    int id = y * width + x;
                    float depth = w * a.Z + u * b.Z + v * c.Z;
                    if (depth <= z[id] || (back && skinDepth is not null && depth <= skinDepth[id]))
                        continue;
                    z[id] = depth;
                    var color = back ? Vector3.Zero : w * shades[i] + u * shades[j] + v * shades[k];
                    // Interpolate the original signed distances so only the
                    // part beyond the 1 mm clearance plane turns red.
                    if (overrun != null && w * overrun[i] + u * overrun[j] + v * overrun[k] > 0)
                        color = new(255, 25, 30);
                    if (fill) color = Heat(w * wi + u * wj + v * wk);
                    if (edges != Edges.None)
                    {
                        float edge = (edges & Edges.AB) != 0 ? v * heights.X : float.PositiveInfinity;
                        if ((edges & Edges.BC) != 0) edge = Math.Min(edge, w * heights.Y);
                        if ((edges & Edges.CA) != 0) edge = Math.Min(edge, u * heights.Z);
                        // Shared edges get half the stroke from each quad.
                        float coverage = Math.Clamp(.5f + .5f * edgeWidth - edge, 0, 1);
                        var stroke = new Vector3(255);
                        if (fill) stroke = color * .7f;
                        else if (coverage > 0 && marked)
                        {
                            if (wi >= 0 && wj >= 0 && edge == v * heights.X) stroke = Heat(w * wi + u * wj);
                            if (wj >= 0 && wk >= 0 && edge == w * heights.Y) stroke = Heat(u * wj + v * wk);
                            if (wk >= 0 && wi >= 0 && edge == u * heights.Z) stroke = Heat(v * wk + w * wi);
                        }
                        color = Vector3.Lerp(color, stroke, coverage);
                    }
                    pixels[4 * id] = (byte)color.Z;
                    pixels[4 * id + 1] = (byte)color.Y;
                    pixels[4 * id + 2] = (byte)color.X;
                }
        }
        static Vector3 Heat(float weight) =>
            Vector3.Lerp(new(255), new(0, 65, 255), Math.Clamp(weight, 0, 1));
        static float Cross(Vector3 a, Vector3 b) => a.X * b.Y - a.Y * b.X;
    }
}
