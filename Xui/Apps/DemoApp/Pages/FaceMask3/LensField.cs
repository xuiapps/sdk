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

    internal readonly record struct Overlay(Vector3 Center, Vector3[] Overlap, Vector3[][] Rings);

    internal static Overlay[] Build(LensPlane plane, MaskLenses.Lens[] lenses, Vector3 first, Vector3 second,
        float? commonRelief = null)
    {
        LensField[] fields = [FromPupil(plane, first), FromPupil(plane, second)];
        // For a design overlay, keep the measured gaze intersections but draw
        // both sets of angular guides at the same nominal eye relief.
        if (commonRelief is float relief)
            for (int i = 0; i < fields.Length; i++)
                fields[i] = fields[i] with { Relief = relief };
        if (fields.Any(f => f.Relief <= 0) || lenses.Any(l => l.Outline.Length == 0)) return [];
        // Intersect the two finished openings once in angular space.
        // Each ray uses the same head-space direction for both eyes.
        var common = new Vector3[MaskLenses.Steps];
        for (int i = 0; i < common.Length; i++)
        {
            var (sin, cos) = MathF.SinCos(i * MathF.Tau / common.Length);
            var ray = plane.Across * sin + plane.Up * cos;
            var across = plane.Across * cos - plane.Up * sin;
            float a = Limit(lenses[0].Outline, fields[0], ray, across);
            float b = Limit(lenses[1].Outline, fields[1], ray, across);
            if (!float.IsFinite(a) || !float.IsFinite(b)) return [];
            common[i] = Math.Min(a, b) * ray;
        }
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
            var overlap = common.Select(slope => field.Center + field.Relief * slope).ToArray();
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
            result[eye] = new(field.Center, overlap, rings.ToArray());
        }
        return result;
    }

    // The projected pupil can be off the polar center of the fitted
    // lens. Intersect its actual segments, including the closing edge.
    private static float Limit(Vector3[] rim, LensField field, Vector3 ray, Vector3 across)
    {
        float nearest = float.PositiveInfinity;
        var a = rim[^1] - field.Center;
        float da = Vector3.Dot(a, across);
        foreach (var vertex in rim)
        {
            var b = vertex - field.Center;
            float db = Vector3.Dot(b, across);
            if ((da < 0) != (db < 0))
            {
                float distance = Vector3.Dot(Vector3.Lerp(a, b, da / (da - db)), ray);
                if (distance > 0) nearest = Math.Min(nearest, distance);
            }
            a = b;
            da = db;
        }
        return nearest / field.Relief;
    }
}
