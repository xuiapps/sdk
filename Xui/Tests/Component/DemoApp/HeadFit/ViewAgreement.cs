using Xui.Apps.DemoApp.Pages.FaceModels;
using System.Numerics;

namespace Xui.Tests.DemoApp.HeadFit;

/// <summary>Compare three single-view reconstructions after registration but before
/// mixing camera angles. Missing support stays unknown. No extra fit is performed.</summary>
internal sealed class ViewAgreement
{
    internal record Pair(int First, int Second, string Region, int Nodes, float BiasMm, float MedianMm, float P95Mm);
    internal record PathStats(string Name, int Samples, int OnMesh, int Compared, int WithinOneMm,
        float? P95Mm, float? PeakMm);
    internal List<PathStats> Paths { get; } = [];
    internal Dictionary<string, float?[]> Samples { get; } = [];
    internal List<Pair> Pairs { get; } = [];
    internal float?[] Range { get; } = new float?[HeadSurface.Count];

    internal ViewAgreement(HeadSurface mesh, Anatomy plan, RegisteredFrame[] frames)
    {
        var differences = new List<float?[]>();
        var views = frames.GroupBy(f => f.Index / 5).OrderBy(g => g.Key)
            .Select(g => (View: g.Key, Mesh: HeadSurface.Build(g.ToArray()))).ToArray();
        for (int i = 0; i < views.Length; i++)
        for (int j = i + 1; j < views.Length; j++)
        {
            var delta = new float?[HeadSurface.Count];
            differences.Add(delta);
            var a = views[i];
            var b = views[j];
            var regions = new Dictionary<string, List<float>>();
            foreach (int k in mesh.Active)
            {
                var v = mesh.Nodes[k];
                var first = a.Mesh.Nodes[k];
                var second = b.Mesh.Nodes[k];
                if (first.Frames < 2 || second.Frames < 2) continue;
                float residual = Vector3.Dot(second.Point - first.Point, v.Normal);
                delta[k] = residual;
                Range[k] = Math.Max(Range[k] ?? 0, Math.Abs(residual));
                string region = FitReport.Region(v.Point, mesh.EyeHalfSpan);
                if (!regions.TryGetValue(region, out var values)) regions.Add(region, values = []);
                values.Add(residual);
            }
            foreach (var (region, values) in regions)
            {
                float bias = values.Order().ElementAt(values.Count / 2);
                var abs = values.Select(Math.Abs).Order().ToArray();
                Pairs.Add(new(a.View, b.View, region, values.Count, bias, abs[abs.Length / 2],
                    abs[(int)Math.Ceiling(.95 * abs.Length) - 1]));
            }
        }

        // A sample is comparable only if a common pair of views observed all
        // three corners. Do not mix unrelated differences across a seam.
        foreach (var guide in plan.Paths)
        {
            var values = new float?[guide.Samples.Length];
            for (int i = 0; i < values.Length; i++)
            {
                if (guide.Samples[i] is not { } h) continue;
                var (a,b,c) = h.Face;
                foreach (var d in differences)
                    if (d[a] is { } x && d[b] is { } y && d[c] is { } z)
                    {
                        float offset = Vector3.Dot(h.Barycentric, new(x,y,z));
                        values[i] = Math.Max(values[i] ?? 0, Math.Abs(offset));
                    }
            }
            Samples[guide.Name] = values;
            var valid = values.OfType<float>().Order().ToArray();
            Paths.Add(new(guide.Name, values.Length, guide.Samples.Count(h => h is not null), valid.Length,
                valid.Count(v => v <= 1), valid.Length == 0 ? null : valid[(int)Math.Ceiling(.95 * valid.Length) - 1],
                valid.Length == 0 ? null : valid[^1]));
        }
    }
}
