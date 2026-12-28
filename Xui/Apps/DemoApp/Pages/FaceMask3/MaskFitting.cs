using System.Collections.Concurrent;
using System.Numerics;
using Xui.Apps.DemoApp.Pages.FaceModels;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>One scan's automatic path. Only complete, independent meshes cross to the renderer.</summary>
internal sealed class MaskFitting
{
    internal const int Cut = 50, Pad = 75, RelaxTenths = 30, Smoothing = 75;
    internal MaskContours Plan { get; }
    internal MaskTrim? Curves { get; }
    internal MaskLenses Lenses { get; }
    internal LensRefinement Finish { get; }
    internal MaskLenses.Lens[] Rims { get; }
    internal LensField.Overlay[] Fields { get; }
    internal NoseCover? Cover { get; private set; }
    internal LensLoft? Loft { get; private set; }
    internal MaskContours.Segment[][] FaceClearance => Lenses.FaceClearance;
    internal Vector3?[][] Projections { get; }
    private readonly CancellationToken token;
    internal readonly record struct Step(float Progress, string Caption, TempleMesh Mesh, NoseCover Cover);
    private readonly ConcurrentQueue<Step> steps = new();

    // Fusion publishes its final surface at 94%. Keep the ring moving
    // through the remaining work, reserving 100% for the UI handoff.
    internal static MaskFitting Prepare(HeadSurface surface, CancellationToken token, Action<float> progress)
    {
        token.ThrowIfCancellationRequested();
        var plan = new MaskContours(surface);
        progress(.96f);
        return new(plan, token, progress);
    }

    internal MaskFitting(MaskContours plan, CancellationToken token, Action<float>? progress = null)
    {
        Plan = plan;
        this.token = token;
        Curves = plan.Complete ? MaskTrim.Create(plan, Cut / 100f, Pad / 100f) : null;
        Projections = Curves?.ProjectEyes(plan) ?? [];
        progress?.Invoke(.97f);
        // Dispatch at eye boundaries, not on all 1,536 clearance checks.
        Lenses = new(plan, token, progress: fraction =>
        {
            if (fraction == .5f) progress?.Invoke(.98f);
            if (fraction == 1) progress?.Invoke(.99f);
        });
        Finish = new(plan, Lenses, token);
        Rims = Finish.At(100);
        Fields = LensField.Build(Lenses.Plane, Rims, Lenses.Pupil(plan.Surface, -1), Lenses.Pupil(plan.Surface, 1));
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
        var cover = new NoseCover(raw, Plan);
        int index = 0;
        void Publish(string status, TempleMesh mesh) => steps.Enqueue(new(++index / 19f, status, mesh, cover.Snapshot(mesh)));
        void Relaxing(TempleMesh mesh) => Publish("Relaxing the mesh", mesh);
        void Fitting(TempleMesh mesh) => Publish("Fitting the mask", mesh);
        void SmoothingMesh(TempleMesh mesh) => Publish("Smoothing the mask", mesh);
        Relaxing(raw);
        var solver = new MaskRefinement(raw, Plan.Profile, curves) { Nose = new(cover, raw, Plan.Profile) };
        var relaxed = solver.Relax(RelaxTenths / 10f, Relaxing, token);
        Fitting(relaxed);
        var fit = solver.Fit(relaxed, Fitting, token);
        SmoothingMesh(fit.Mesh);
        var mask = solver.Smooth(fit, Smoothing / 100f, SmoothingMesh, token);
        Cover = cover.Snapshot(mask);
        if (Rims.All(l => l.Outline.Length == MaskLenses.Steps))
            Loft = new LensLoft(mask, this, token);
        return mask;
    }
}
