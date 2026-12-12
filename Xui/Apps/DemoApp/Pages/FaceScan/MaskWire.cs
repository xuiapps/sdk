using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

public readonly record struct MaskVertex(Vector3 Position, bool Supported);
public sealed record MaskWire(MaskVertex[] Vertices, bool Boundary)
{
    internal static MaskWire[] Build(FaceGeometryPlan plan, (Vector3? Inner, Vector3? Outer) leftTemple,
        (Vector3? Inner, Vector3? Outer) rightTemple, MaskSurface surface, CancellationToken token)
    {
        if (plan.VerticalLandmarks.Length < 2) return [];
        const int sectors = 8, subdivisions = 8, columns = sectors * subdivisions, rows = 5;
        float half = plan.EyeSpan / 2;
        // Corresponding stations run from the bridge around the right side, across
        // the forehead, and back around the left side in the same order on both rims.
        Vector3?[] Stations(bool outer)
        {
            Vector3? Vertical(bool right, bool brow) => plan.VerticalLandmarks
                .Where(p => (p.X > 0) == right && (brow
                    ? (outer ? p.Y > 25 : p.Y == 25)
                    : p.Y == (outer ? -40 : -20)))
                .Select(p => (Vector3?)p).FirstOrDefault();
            var rightBrow = Vertical(true, true);
            var leftBrow = Vertical(false, true);
            float browY = ((leftBrow?.Y ?? rightBrow?.Y ?? 0) + (rightBrow?.Y ?? leftBrow?.Y ?? 0)) / 2;
            Vector3? center = null;
            if (browY > 0)
                foreach (var run in plan.UpperRidge)
                    if (FaceGeometryPlan.AtHeight(run, browY + 4) is { } p) { center = p; break; }
            return [outer ? plan.NoseAnchors?.Lower : plan.NoseAnchors?.Upper, Vertical(true, false),
                outer ? rightTemple.Outer : rightTemple.Inner, rightBrow, center, leftBrow,
                outer ? leftTemple.Outer : leftTemple.Inner, Vertical(false, false)];
        }

        var inner = Stations(false);
        var outer = Stations(true);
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
            for (int i = 0; i < sectors; i++)
            {
                if (measured[i] is { } p) guide[i] = p;
                else if (measured[(sectors - i) % sectors] is { } mirror)
                    guide[i] = mirror with { X = -mirror.X };
            }
            return guide;
        }

        var innerGuide = Guides(inner, false);
        var outerGuide = Guides(outer, true);
        var grid = new MaskVertex[rows, columns];
        for (int col = 0; col < columns; col++)
        {
            token.ThrowIfCancellationRequested();
            int i = col / subdivisions, next = (i + 1) % sectors;
            bool station = col % subdivisions == 0;
            float t = (col % subdivisions) / (float)subdivisions;
            var a = Curve(innerGuide, i, t);
            var b = Curve(outerGuide, i, t);
            bool innerKnown = inner[i].HasValue && (station || inner[next].HasValue);
            bool outerKnown = outer[i].HasValue && (station || outer[next].HasValue);
            for (int row = 0; row < rows; row++)
            {
                float v = row / (float)(rows - 1);
                var guide = Vector3.Lerp(a, b, v);
                var fit = surface.Fit(guide, i == 0 || next == 0);
                bool known = (row == rows - 1 || innerKnown) && (row == 0 || outerKnown);
                bool pinned = station && known && (row == 0 || row == rows - 1);
                grid[row, col] = new(pinned ? guide : fit.Position, known && fit.Supported);
            }
        }

        var wires = new List<MaskWire>();
        foreach (int row in new[] { 0, rows / 2, rows - 1 })
        {
            var loop = new MaskVertex[columns + 1];
            for (int col = 0; col <= columns; col++) loop[col] = grid[row, col % columns];
            wires.Add(new(loop, row != rows / 2));
        }
        for (int col = 0; col < columns; col += 2)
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
