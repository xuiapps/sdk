using System.Numerics;
using Xui.Apps.DemoApp.Pages.FaceScan;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>Angular opening at a pupil for parallel gaze, before refraction.</summary>
internal readonly record struct LensField(Vector3 Center, float Relief)
{
    internal static LensField FromPupil(LensPlane plane, Vector3 pupil)
    {
        float relief = Vector3.Dot(plane.Origin - pupil, plane.Normal);
        return new(pupil + relief * plane.Normal, relief);
    }

    // Keep the same direction in head space. A temporal ray at one eye
    // is a nasal ray at the other, even for perfectly symmetric lenses.
    internal Vector3 Transfer(LensField from, Vector3 point) =>
        Center + (point - from.Center) * (Relief / from.Relief);

    internal float Radius(int degrees) => Relief * MathF.Tan(degrees * MathF.PI / 180);

    internal readonly record struct Overlay(Vector3 Center, Vector3[] Opposite, Vector3[][] Rings);

    internal static Overlay[] Build(LensPlane plane, MaskLenses.Lens[] lenses, Vector3 first, Vector3 second)
    {
        LensField[] fields = [FromPupil(plane, first), FromPupil(plane, second)];
        if (fields.Any(f => f.Relief <= 0) || lenses.Any(l => l.Outline.Length == 0)) return [];
        var result = new Overlay[2];
        const int steps = 96;
        Span<Vector3> directions = stackalloc Vector3[steps];
        for (int i = 0; i < steps; i++)
        {
            var (sin, cos) = MathF.SinCos(i * MathF.Tau / steps);
            directions[i] = plane.Across * sin + plane.Up * cos;
        }
        for (int eye = 0; eye < 2; eye++)
        {
            var field = fields[eye];
            var other = fields[1 - eye];
            var transferred = lenses[1 - eye].Outline.Select(p => field.Transfer(other, p)).ToArray();
            float extent = lenses[eye].Outline.Max(p => Vector3.Distance(p, field.Center));
            var rings = new List<Vector3[]>();
            for (int degrees = 5; degrees < 90; degrees += 5)
            {
                float radius = field.Radius(degrees);
                if (radius > extent) break;
                var ring = new Vector3[steps];
                for (int i = 0; i < steps; i++) ring[i] = field.Center + radius * directions[i];
                rings.Add(ring);
            }
            result[eye] = new(field.Center, transferred, rings.ToArray());
        }
        return result;
    }
}
