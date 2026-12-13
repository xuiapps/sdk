using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

public readonly record struct MaskVertex(Vector3 Position, bool Supported);
public sealed record MaskWire(MaskVertex[] Vertices, bool Boundary)
{
    internal static MaskWire[] Build(FaceGeometryPlan plan, (Vector3? Inner, Vector3? Outer) leftTemple,
        (Vector3? Inner, Vector3? Outer) rightTemple, MaskSurface surface, ControlSurface measured,
        CancellationToken token, out Vector3[] addedControls)
    {
        addedControls = [];
        if (plan.VerticalLandmarks.Length < 2) return [];
        const int sectors = 20, subdivisions = 5, columns = sectors * subdivisions, rows = 5;
        float half = plan.EyeSpan / 2;
        var inner = plan.RimStations(false, leftTemple.Inner, rightTemple.Inner);
        var outer = plan.RimStations(true, leftTemple.Outer, rightTemple.Outer);
        // Missing stations still give the preview an inspectable guide. Edges using
        // those stations are explicitly provisional, including reflected estimates.
        Vector3[] Guides(Vector3?[] measured, bool outside)
        {
            float cheek = outside ? -40 : -20;
            float brow = outside ? 55 : 25;
            float temple = half * (outside ? 2.2f : 1.8f);
            Vector3[] guide = [new(0, outside ? -15 : 5, 28), new(half, cheek, 10),
                new(temple, 0, outside ? -25 : 0), new(half, brow, 10), new(0, brow + 4, 12),
                new(-half, brow, 10), new(-temple, 0, outside ? -25 : 0), new(-half, cheek, 10)];
            for (int i = 0; i < guide.Length; i++)
            {
                if (measured[i] is { } p) guide[i] = p;
                else if (measured[(guide.Length - i) % guide.Length] is { } mirror)
                    guide[i] = mirror with { X = -mirror.X };
            }
            return guide;
        }

        static Vector3 Sagittal(Vector3 p) => p with { X = 0 };
        static Vector3? Midpoint(Vector3? a, Vector3? b) =>
            a.HasValue && b.HasValue ? Sagittal((a.Value + b.Value) / 2) : null;
        static Vector3 Perpendicular(Vector3 delta, int forward)
        {
            var n = new Vector3(0, -delta.Z, delta.Y);
            if (n.Z * forward < 0) n = -n;
            return n.LengthSquared() > .0001f ? Vector3.Normalize(n) : default;
        }

        var nearBrow = Midpoint(inner[3], inner[5]);
        var farBrow = Midpoint(outer[3], outer[5]);
        var foreheadRay = nearBrow.HasValue && farBrow.HasValue
            ? Perpendicular(farBrow.Value - nearBrow.Value, 1) : default;
        var noseRay = plan.NoseAnchors is { } anchors
            ? Perpendicular(Sagittal(anchors.Lower) - Sagittal(anchors.Upper), -1) : default;
        var purple = new List<Vector3>();

        // Both rims use the same station order. From cheek to cheek there are
        // seven columns: blue, under-eye, nose flank, ridge, flank, under-eye, blue.
        (Vector3[] Guides, Vector3?[] Hits) Refine(Vector3?[] baseHits, bool outside)
        {
            var coarse = Guides(baseHits, outside);
            var ellipse = outside ? plan.Contours.Arcs : plan.Contours.InnerArcs;
            int[] stations = [0, 3, 6, 9, 10, 11, 14, 17];
            var guide = new Vector3[sectors];
            var hits = new Vector3?[sectors];
            for (int i = 0; i < stations.Length; i++)
            {
                int next = (i + 1) % stations.Length;
                int count = (stations[next] - stations[i] + sectors) % sectors;
                for (int j = 0; j < count; j++)
                    guide[stations[i] + j] = Vector3.Lerp(coarse[i], coarse[next], j / (float)count);
                hits[stations[i]] = baseHits[i];
            }
            void Control(int station, Vector3? hit)
            {
                hits[station] = hit;
                if (hit is not { } p) return;
                guide[station] = p;
                purple.Add(p);
            }

            var brow = outside ? farBrow : nearBrow;
            Control(10, brow.HasValue && foreheadRay != default ? measured.Ray(brow.Value, foreheadRay) : null);
            var cheekMid = Midpoint(baseHits[1], baseHits[7]);
            Vector3? flankOrigin = null;
            if (baseHits[0] is { } ridgeAnchor && cheekMid.HasValue && noseRay != default)
            {
                var center = Sagittal(ridgeAnchor);
                flankOrigin = center + noseRay * (Vector3.Distance(center, cheekMid.Value) / 3);
            }
            foreach (int side in new[] { 1, -1 })
            {
                int greenIndex = side == 1 ? 2 : 6;
                int cheekIndex = side == 1 ? 1 : 7;
                int browIndex = side == 1 ? 3 : 5;
                int greenStation = stations[greenIndex];
                if (baseHits[greenIndex] is { } green)
                {
                    for (int j = 1; j <= 2; j++)
                    {
                        token.ThrowIfCancellationRequested();
                        float t = j / 3f;
                        if (baseHits[browIndex] is { } blue)
                            Control(greenStation + side * j, measured.Third(plan, green, blue, t, (j - 1) * .5f, ellipse));
                        if (baseHits[cheekIndex] is { } cheek)
                            Control(greenStation - side * j, measured.Third(plan, green, cheek, t, t, ellipse));
                    }
                }
                if (baseHits[1] is { } right && baseHits[7] is { } left)
                {
                    var p = Vector3.Lerp(left, right, side == 1 ? .875f : .125f);
                    Control(side == 1 ? 2 : 18, measured.Ray(p with { Z = -150 }, Vector3.UnitZ));
                    if (flankOrigin is { } origin)
                        Control(side == 1 ? 1 : 19, surface.AverageNearRay(origin, side * Vector3.UnitX, Math.Abs(p.X)));
                }
            }
            return (guide, hits);
        }

        var (innerGuide, innerHits) = Refine(inner, false);
        var (outerGuide, outerHits) = Refine(outer, true);
        addedControls = purple.ToArray();
        var grid = new MaskVertex[rows, columns];
        for (int col = 0; col < columns; col++)
        {
            token.ThrowIfCancellationRequested();
            int i = col / subdivisions, next = (i + 1) % sectors;
            bool station = col % subdivisions == 0;
            float t = (col % subdivisions) / (float)subdivisions;
            var a = Curve(innerGuide, i, t);
            var b = Curve(outerGuide, i, t);
            bool innerKnown = innerHits[i].HasValue && (station || innerHits[next].HasValue);
            bool outerKnown = outerHits[i].HasValue && (station || outerHits[next].HasValue);
            for (int row = 0; row < rows; row++)
            {
                float v = row / (float)(rows - 1);
                var guide = Vector3.Lerp(a, b, v);
                var fit = surface.Fit(guide, i < 3 || i >= 17);
                bool known = (row == rows - 1 || innerKnown) && (row == 0 || outerKnown);
                bool pinned = station && known && (row == 0 || row == rows - 1);
                grid[row, col] = new(pinned ? guide : fit.Position, known && fit.Supported);
            }
        }

        var wires = new List<MaskWire>();
        foreach (int row in new[] { 0, rows - 1 })
        {
            var loop = new MaskVertex[columns + 1];
            for (int col = 0; col <= columns; col++) loop[col] = grid[row, col % columns];
            wires.Add(new(loop, true));
        }
        for (int col = 0; col < columns; col += subdivisions)
        {
            var rib = new MaskVertex[rows];
            for (int row = 0; row < rows; row++) rib[row] = grid[row, col];
            wires.Add(new(rib, false));
        }
        return wires.ToArray();
    }

    private static Vector3 Curve(Vector3[] controls, int i, float t)
    {
        int n = controls.Length;
        var a = controls[(i + n - 1) % n];
        var b = controls[i];
        var c = controls[(i + 1) % n];
        var d = controls[(i + 2) % n];
        // Periodic cubic Hermite interpolation with shared tangents at each landmark.
        float u = 1 - t;
        return u * u * (1 + 2 * t) * b + t * t * (3 - 2 * t) * c
            + .5f * t * u * (u * (c - a) - t * (d - b));
    }
}
