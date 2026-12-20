using Xui.Apps.DemoApp.Pages.FaceModels;
using System.Numerics;
using static Xui.Apps.DemoApp.Pages.FaceModels.HeadSurface;

namespace Xui.Tests.DemoApp.HeadFit;

/// <summary>Separate split-burst precision from raw sample residuals and shape.
/// These are geometric measurements. No material stiffness or load is assumed.</summary>
internal sealed class FitReport
{
    internal record Stats(string Region, int Tested, int Total, float? Median, float? P95, float? Worst);
    internal record Contact(string Region, float? SplitMm, float? SignedMm, float? ProudMm, string Action);
    internal InversePatch? Patch { get; }
    internal InversePatch? SplitPatch { get; }
    internal SeatProbe Seating { get; }
    internal List<Stats> Split { get; } = [];
    internal List<Stats> HeldOut { get; } = [];
    internal Dictionary<string, float?> Drift { get; } = [];
    internal Contact?[] Map { get; } = new Contact?[Count];

    internal static string Region(Vector3 p, float eye)
    {
        float x = Math.Abs(p.X);
        if (p.Z < -65)
            return "Auricular";
        if (p.Z < -16 || x > 58)
            return "Temple";
        if (p.Y > 28)
            return "Forehead";
        if (x < 15 && p.Y is >= -50 and <= 16)
            return "Nose";
        if (p.Y is > 9 and <= 28)
            return "Brow";
        if (Math.Abs(x - eye) < 18 && p.Y is >= -13 and <= 9)
            return "Orbit";
        return "Cheek";
    }

    private static Stats Measure(string name, IEnumerable<float> errors, int count)
    {
        var sorted = errors.Order().ToArray();
        float? P(float q) => sorted.Length == 0 ? null : sorted[(int)MathF.Ceiling(q * sorted.Length) - 1];
        return new(name, sorted.Length, count, P(.5f), P(.95f), P(1));
    }

    internal FitReport(HeadSurface mesh, Anatomy plan, HeadSurface even, HeadSurface odd,
        IEnumerable<RegisteredFrame> heldOut, ViewAgreement agreement)
    {
        var a = new Anatomy(even);
        var b = new Anatomy(odd);
        Seating = new SeatProbe(a, even, odd);
        Patch = InversePatch.Create(plan, b);
        SplitPatch = InversePatch.Create(a, b);
        foreach (var name in plan.Marks.Keys)
            Drift[name] = a.Marks.TryGetValue(name, out var first) && b.Marks.TryGetValue(name, out var second)
                ? Vector3.Distance(first.Point, second.Point) : null;

        foreach (int k in mesh.Active)
        {
            var v = mesh.Nodes[k];
            string region = Region(v.Point, mesh.EyeHalfSpan);
            float? signed = even.Nodes[k].Frames > 0 && odd.Nodes[k].Frames > 0
                ? Vector3.Dot(odd.Nodes[k].Point - even.Nodes[k].Point, v.Normal) : null;
            float? split = signed.HasValue ? Math.Abs(signed.Value) : null;
            // Relative protrusion above a ring of measured neighbours, useful
            // for finding where a flat pad could make isolated first contact.
            float sum = 0;
            int samples = 0, quadrants = 0;
            for (int y = Math.Max(Bottom, Y(k) - 6); y <= Math.Min(Top, Y(k) + 6); y++)
                for (int u = Math.Max(-HeadSurface.Half, U(k) - 11); u <= Math.Min(HeadSurface.Half, U(k) + 11); u++)
                {
                    var other = mesh.Nodes[Id(u, y)];
                    if (other.Frames == 0)
                        continue;
                    var d = v.Point - other.Point;
                    if (d.LengthSquared() is < 12.25f or > 30.25f)
                        continue;
                    sum += Vector3.Dot(v.Normal, d);
                    samples++;
                    quadrants |= 1 << ((y > Y(k) ? 2 : 0) + (u > U(k) ? 1 : 0));
                }
            float? proud = samples >= 8 && quadrants == 15 ? sum / samples : null;
            string action = region == "Orbit" ? "Exclude"
                : split is null or > 1 || agreement.Range[k] is null or > 1 || proud is null || v.Spread > 1 || region == "Auricular" ? "Inspect"
                : region == "Nose" || proud > .45f ? "Relief" : "Compare";
            Map[k] = new(region, split, signed, proud, action);
        }
        foreach (var group in mesh.Active.GroupBy(k => Map[k]!.Region))
            Split.Add(Measure(group.Key, group.Select(k => Map[k]!.SplitMm).OfType<float>(), group.Count()));

        // Test actual odd-frame depth samples against the even-only sheet.
        // ICP is estimated independently of the even frames. Use the same
        // chart address and the local normal to avoid counting tangential sampling.
        var errors = new Dictionary<string, List<float>>();
        var totals = new Dictionary<string, int>();
        foreach (var f in heldOut.Where(f => f.Fit.Accepted))
            foreach (ref readonly var sample in f.Frame.Samples.AsSpan())
            {
                var p = Vector3.Transform(sample.Position, f.ToLocal);
                var (u, r) = Chart(p);
                if (Math.Abs(u) >= HeadSurface.Half || p.Y <= Bottom || p.Y >= Top || r is < 28 or > 132)
                    continue;
                string region = Region(p, mesh.EyeHalfSpan);
                totals[region] = totals.GetValueOrDefault(region) + 1;
                var target = even.Nodes[Id((int)MathF.Round(u), (int)MathF.Round(p.Y))];
                if (target.Frames == 0)
                    continue;
                if (!errors.TryGetValue(region, out var values))
                    errors[region] = values = [];
                values.Add(Math.Abs(Vector3.Dot(p - target.Point, target.Normal)));
            }
        foreach (var (region, count) in totals)
            HeldOut.Add(Measure(region, errors.GetValueOrDefault(region) ?? [], count));
    }
}
