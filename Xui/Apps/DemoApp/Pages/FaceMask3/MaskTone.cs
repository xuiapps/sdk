using System.Numerics;
using Xui.Core.Canvas;
using Xui.ToolKit.UI.Design;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

internal static class MaskTone
{
    // One vote per patch, regardless of sampling density. The bridge and
    // forehead junctions are the two red poles of the original quad mesh.
    internal static Vector3 Sample(MaskContours plan, TempleMesh mesh)
    {
        var surface = plan.Surface;
        var patches = new List<Vector3>(6);
        if (surface.Colors is { } colors)
        {
            if (mesh.ForeheadPole >= 0) Patch(mesh.Points[mesh.ForeheadPole]);
            if (mesh.NosePole >= 0) Patch(mesh.Points[mesh.NosePole]);
            foreach (int i in new[] { 1, 3, 4, 6 })
                if (plan.Inner.Marks[i] is { } inner && plan.Outer.Marks[i] is { } outer)
                    Patch((inner + outer) * .5f);

            void Patch(Vector3 location)
            {
                var center = plan.Profile.Snap(location) ?? location;
                var sum = Vector3.Zero;
                float mass = 0;
                foreach (int k in surface.Active)
                {
                    var color = colors[k];
                    if (color.W <= 0) continue;
                    float weight = 1 - Vector3.DistanceSquared(center, surface.Nodes[k].Point) / 9;
                    if (weight <= 0) continue;
                    sum += new Vector3(color.X, color.Y, color.Z) * weight;
                    mass += weight;
                }
                if (mass > 0) patches.Add(sum / mass);
            }
        }
        return Average(patches);
    }

    internal static Vector3 Average(List<Vector3> samples)
    {
        if (samples.Count == 0) return new(164, 164, 164);
        // Chroma-weighted circular hue avoids averaging 359° and 1° to cyan.
        // Downweight patches far from the typical color (hair or hard shadows).
        var lab = samples.ConvertAll(rgb =>
        {
            var c = new Oklch(new Color(rgb.X / 255, rgb.Y / 255, rgb.Z / 255, 1));
            float angle = (float)c.H * MathF.PI / 180;
            return new Vector3((float)c.L, (float)c.C * MathF.Cos(angle), (float)c.C * MathF.Sin(angle));
        });
        var typical = lab.MinBy(a => lab.Sum(b => Vector3.Distance(a, b)));
        var sum = Vector3.Zero;
        float mass = 0;
        foreach (var sample in lab)
        {
            float weight = 1 / (1 + Vector3.DistanceSquared(typical, sample) / .01f);
            sum += weight * sample;
            mass += weight;
        }
        var mean = sum / mass;
        var result = new Oklch(mean.X, new Vector2(mean.Y, mean.Z).Length(),
            MathF.Atan2(mean.Z, mean.Y) * 180 / MathF.PI).ToColor();
        return new Vector3((float)result.Red, (float)result.Green, (float)result.Blue) * 255;
    }
}
