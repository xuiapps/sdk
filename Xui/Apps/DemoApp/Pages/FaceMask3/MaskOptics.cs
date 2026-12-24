using System.Numerics;
using static Xui.Apps.DemoApp.Pages.FaceModels.HeadSurface;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>Two independent closed lens solids in head-local millimeters.</summary>
internal sealed class MaskOptics
{
    internal const float Thickness = 2;
    private readonly Vector3[] fitted;
    private readonly MaskLenses lenses;
    internal bool IsPreview { get; private set; }
    internal MaskLenses.Lens[] Eyes => lenses.Eyes;
    private Vector3 normal;
    internal Vector3 ProjectDip(Vector3 dip) =>
        dip + normal * (lenses.Plane.Origin.Length() - Vector3.Dot(dip, normal));
    private Vector3[]? preview;
    internal Vector3[] Glass { get; private set; }
    internal List<Triangle> Caps { get; } = [];
    internal List<Triangle> Edges { get; } = [];

    internal MaskOptics(MaskLenses lenses)
    {
        var glass = new List<Vector3>();
        for (int i = 0; i < lenses.Eyes.Length; i++)
            Extrude(glass, lenses.Eyes[i], i == 0 ? -1 : 1, lenses.Plane.Normal);
        this.lenses = lenses;
        normal = lenses.Plane.Normal;
        Glass = fitted = glass.ToArray();
    }

    // Both eye centers lie on the X axis. Rotate the last fitted solid
    // about that axis directly from its original pose, never cumulatively.
    internal void PreviewGaze(int degrees)
    {
        IsPreview = true;
        if (degrees == lenses.Gaze)
        {
            normal = lenses.Plane.Normal;
            Glass = fitted;
            return;
        }
        var rotation = Matrix4x4.CreateRotationX((degrees - lenses.Gaze) * MathF.PI / 180);
        normal = Vector3.TransformNormal(lenses.Plane.Normal, rotation);
        preview ??= new Vector3[fitted.Length];
        for (int i = 0; i < fitted.Length; i++)
            preview[i] = Vector3.Transform(fitted[i], rotation);
        Glass = preview;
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
