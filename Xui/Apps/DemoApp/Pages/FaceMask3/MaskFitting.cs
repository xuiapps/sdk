using System.Collections.Concurrent;
using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>One scan's automatic path. Only complete, independent meshes cross to the renderer.</summary>
internal sealed class MaskFitting
{
    internal const int Cut = 50, Pad = 75, RelaxTenths = 30, Smoothing = 75;
    internal MaskContours Plan { get; }
    internal MaskTrim? Curves { get; }
    internal MaskLenses Lenses { get; }
    internal MaskContours.Segment[][] FaceClearance { get; }
    internal Vector3?[][] Projections { get; }
    private readonly CancellationToken token;
    internal readonly record struct Step(float Progress, string Caption, TempleMesh Mesh);
    private readonly ConcurrentQueue<Step> steps = new();

    // Prepare visibility samples on the reconstruction worker before enabling Next.
    internal MaskFitting(MaskContours plan, CancellationToken token)
    {
        Plan = plan;
        this.token = token;
        Curves = plan.Complete ? MaskTrim.Create(plan, Cut / 100f, Pad / 100f) : null;
        Projections = Curves?.ProjectEyes(plan) ?? [];
        Lenses = new(plan, token);
        FaceClearance = LensClearance.OnFace(plan.Surface, Lenses.Plane,
            Lenses.Eyes.Select(lens => lens.Outline).ToArray(), token);
    }

    internal async Task<MaskLenses> AdjustLenses(int gaze, MaskLenses.Stiffness weights, MaskLenses? cached,
        CancellationToken superseded, Action<float> progress)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, superseded);
        return await Task.Run(() => cached is null ? new MaskLenses(Plan, linked.Token, gaze, weights, progress)
            : new MaskLenses(cached, weights, linked.Token), linked.Token).ConfigureAwait(false);
    }

    internal bool TryRead(out Step step) => steps.TryDequeue(out step);
    internal Task<TempleMesh> Start() => Task.Run(Fit, token);

    private TempleMesh Fit()
    {
        var curves = Curves!;
        var joins = Plan.Spine!.Fit(curves);
        if (joins.Length != 2 || joins.Any(j => j.Branches.Length != 2))
            throw new InvalidDataException("More depth is needed around the bridge.");
        token.ThrowIfCancellationRequested();
        var raw = new TempleMesh(Plan, new MaskBands(Plan, curves, joins, traceGuides: false));
        // A fixed number of snapshots, sampled more often during the first
        // passes where most of the movement occurs. No UI work on this thread.
        // Seven relaxation states, six fit states and five smoothing
        // states precede the final mesh. Advance as the UI displays each.
        int index = 0;
        void Publish(string status, TempleMesh mesh) => steps.Enqueue(new(++index / 19f, status, mesh));
        void Relaxing(TempleMesh mesh) => Publish("Relaxing the mesh", mesh);
        void Fitting(TempleMesh mesh) => Publish("Fitting the mask", mesh);
        void SmoothingMesh(TempleMesh mesh) => Publish("Smoothing the mask", mesh);
        Relaxing(raw);
        var solver = new MaskRefinement(raw, Plan.Profile, curves);
        var relaxed = solver.Relax(RelaxTenths / 10f, Relaxing, token);
        Fitting(relaxed);
        var fit = solver.Fit(relaxed, Fitting, token);
        SmoothingMesh(fit.Mesh);
        return solver.Smooth(fit, Smoothing / 100f, SmoothingMesh, token);
    }
}
