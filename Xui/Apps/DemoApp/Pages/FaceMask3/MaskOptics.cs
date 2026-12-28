using System.Numerics;
using static Xui.Apps.DemoApp.Pages.FaceModels.HeadSurface;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>Two independent closed lens solids in head-local millimeters.</summary>
internal sealed class MaskOptics
{
    internal const float Thickness = 2;
    private readonly MaskLenses lenses;
    internal MaskLenses.Lens[] Eyes { get; }
    internal Vector3 ProjectDip(Vector3 dip) =>
        lenses.Plane.ToHead(lenses.Plane.Project(dip));
    internal Xui.Apps.DemoApp.Pages.FaceScan.LensPlane Plane => lenses.Plane;
    internal LensLoft? Loft { get; }
    internal Vector3[] Glass { get; }
    internal List<Triangle> Caps { get; } = [];
    internal List<Triangle> Edges { get; } = [];

    internal MaskOptics(MaskLenses lenses, MaskLenses.Lens[]? rims = null, LensLoft? loft = null)
    {
        Loft = loft;
        Eyes = rims ?? lenses.Eyes;
        var glass = new List<Vector3>();
        for (int i = 0; i < Eyes.Length; i++)
        {
            // The loft traverses each rim in mask order, opposite to the glass.
            var outline = loft?.Grids.Count == 2 ? loft.Grids[i].Rim.Reverse().ToArray() : Eyes[i].Outline;
            Extrude(glass, Eyes[i].Center, outline, i == 0 ? -1 : 1, lenses.Plane.Normal);
        }
        this.lenses = lenses;
        Glass = glass.ToArray();
    }

    private void Extrude(List<Vector3> points, Vector3 center, Vector3[] outline, int side, Vector3 normal)
    {
        int n = outline.Length, back = points.Count, front = back + n + 1;
        var offset = Thickness * normal;
        points.Add(center);
        points.AddRange(outline);
        points.Add(center + offset);
        foreach (var p in outline) points.Add(p + offset);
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
