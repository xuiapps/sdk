using System.Numerics;
using System.Runtime.InteropServices;
using Xui.Apps.DemoApp.Pages.FaceScan;
using Xui.Core.Canvas;
using Xui.Core.UI.Layout;
using Xui.ToolKit.UI.Widgets;
using static Xui.Apps.DemoApp.Pages.Layout.LayoutPreviewStyle;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

internal sealed class MaskStages : FlexBox
{
    private sealed class TrimSlider(string caption, int initial, Action<int> changed) : ScanSlider(100, initial, changed)
    {
        protected override string Caption => caption;
        protected override string Readout => $"{Value:F0}%";
    }

    private sealed class LensGazeSlider(Action<int> changed)
        : ScanSlider(MaskLenses.MaxGaze, MaskLenses.DefaultGaze, changed)
    {
        protected override string Caption => "Gaze";
        protected override string Readout => Value == 0 ? "0° straight ahead" : $"{Value:F0}° down";
    }

    private sealed class StiffnessSlider(string caption, int initial, Action<int> changed)
        : ScanSlider(MaskLenses.Stiffness.Maximum, initial, changed)
    {
        protected override string Caption => caption;
        protected override string Readout => $"{Value:F0}%";
    }

    private sealed class RelaxSlider(int initial, Action<int> changed)
        : ScanSlider(MaskRefinement.MaxRelaxMm * 10, initial, changed)
    {
        protected override string Caption => "Relax quads · travel limit";
        protected override string Readout => $"{Value / 10:0.#} mm";
    }

    private readonly MaskReview viewer;
    private readonly MaskContours plan;
    private readonly Action again;
    private readonly FlexBox controls = new() { FlexDirection = Direction.Column, RowGap = 8 };
    private int cut = MaskFitting.Cut, pad = MaskFitting.Pad;
    private int relaxTenths = MaskFitting.RelaxTenths, smoothing = MaskFitting.Smoothing;
    private readonly MaskFitting? scan;
    internal Task<TempleMesh>? Pending { get; private set; }
    internal Task<MaskLenses>? LensWork { get; private set; }
    private CancellationTokenSource? lensCancel;
    private volatile float lensProgress;
    private int workingGaze;
    private MaskOptics? lastFit;
    private readonly MaskLenses?[] angles = new MaskLenses[MaskLenses.MaxGaze + 1];
    private int gaze = MaskLenses.DefaultGaze;
    private MaskLenses.Stiffness weights = MaskLenses.Stiffness.Default;
    private float elapsed;
    private readonly MaskFooter footer = new();

    internal MaskStages(IImage image, MaskFitting scan, Action again, Matrix4x4? pose)
        : this(image, scan.Plan, again, scan, pose) { }

    internal MaskStages(IImage image, MaskContours plan, Action again)
        : this(image, plan, again, null, null) { }

    private MaskStages(IImage image, MaskContours plan, Action again, MaskFitting? scan,
        Matrix4x4? pose)
    {
        this.plan = plan;
        this.again = again;
        this.scan = scan;
        FlexDirection = Direction.Column;
        RowGap = 12;
        Margin = 12;
        viewer = new MaskReview(image, plan);
        viewer[Grow] = 1;
        viewer[Basis] = 0;
        Add(viewer);
        Add(controls);
        if (scan is null) { Landmarks(); return; }

        // A square preview with the remaining space reserved for the footer.
        viewer[Grow] = 0;
        viewer[Basis] = NFloat.NaN;
        controls[Basis] = 140;
        controls[Shrink] = 0;
        controls[Grow] = 1;
        footer[Grow] = 1;
        footer[Basis] = 0;
        controls.Add(footer);
        viewer.Reveal(scan, pose);
        TraceStatus();
    }

    private void TraceStatus()
    {
        if (scan!.Curves is null) footer.Update(1, "Missing face depth", "Scan again", again, retry: true);
        else footer.Update(viewer.TraceProgress, viewer.Revealing ? "Tracing face contours" : "Face contours",
            "Next · Fit mask", BeginFit);
    }

    private void BeginFit()
    {
        if (Pending is not null) return;
        footer.Update(0, "Building the mesh", "Scan again", again);
        Pending = scan!.Start();
    }

    // Called by the same display clock that consumes the camera pose. Never
    // wait for a pass or let a fast worker flood the main queue with redraws.
    internal void Advance(float seconds, Matrix4x4? pose)
    {
        bool tracing = viewer.Revealing;
        viewer.Advance(seconds, pose);
        if (tracing) TraceStatus();
        if (LensWork is { } lenses) AdvanceLenses(lenses);
        if (Pending is not { } work) return;
        elapsed += seconds;
        if (elapsed < 1f / 15) return;
        elapsed = 0;
        bool complete = work.IsCompleted;
        if (!work.IsFaulted && !work.IsCanceled && scan!.TryRead(out var step))
        {
            footer.Update(step.Progress, step.Caption, "Scan again", again);
            viewer.Show(mesh: step.Mesh, face: MaskReview.FaceDisplay.Overlay);
            return;
        }
        if (!complete) return;
        Pending = null;
        if (work.IsCompletedSuccessfully)
        {
            viewer.Show(mesh: work.Result, face: MaskReview.FaceDisplay.Overlay);
            footer.Update(1, "Your fitted mask", "Next · Add lenses", BeginLenses);
        }
        else
        {
            footer.Update(1, work.Exception?.GetBaseException() is InvalidDataException
                ? "Missing bridge depth" : "Mask fitting failed", "Scan again", again, retry: true);
        }
    }

    private void BeginLenses()
    {
        controls[Basis] = 256;
        viewer[Shrink] = 1;
        controls.Add(new LensGazeSlider(value => { gaze = value; UpdateLenses(); }));
        var pair = new FlexBox { ColumnGap = 8, MinimumHeight = 50 };
        void AddSlider(string caption, int initial, Action<int> changed)
        {
            var slider = new StiffnessSlider(caption, initial, changed);
            slider[Grow] = 1;
            slider[Basis] = 0;
            pair.Add(slider);
        }
        AddSlider("Nose stiffness", weights.Nose,
            value => { weights = weights with { Nose = value }; UpdateLenses(); });
        AddSlider("Brow stiffness", weights.Brow,
            value => { weights = weights with { Brow = value }; UpdateLenses(); });
        controls.Add(pair);
        controls.Move(0, 2);
        angles[scan!.Lenses.Gaze] = scan.Lenses;
        ApplyLenses(scan.Lenses, "Mask and lenses");
    }

    private void ApplyLenses(MaskLenses lenses, string caption)
    {
        bool clear = lenses.Eyes.All(lens => lens.Outline.Length > 0);
        if (clear) lastFit = new MaskOptics(lenses);
        viewer.ShowOptics(clear ? lastFit : null);
        footer.Update(1, clear ? caption : "Try another angle", "Scan again", again, retry: !clear);
    }

    private void UpdateLenses()
    {
        if (workingGaze != gaze) lensCancel?.Cancel();
        var cached = angles[gaze];
        if (cached?.Weights == weights)
        {
            lensCancel?.Cancel();
            ApplyLenses(cached, "Lenses updated");
            return;
        }

        // Slider input moves the glass immediately, even when tracking
        // has paused. This temporary pose has not yet passed clearance.
        lastFit?.PreviewGaze(gaze);
        viewer.ShowOptics(lastFit);
        if (LensWork is not null)
        {
            ShowLensProgress();
            return;
        }
        workingGaze = gaze;
        lensProgress = 0;
        lensCancel = new();
        ShowLensProgress();
        LensWork = scan!.AdjustLenses(gaze, weights, cached, lensCancel.Token, p => lensProgress = p);
    }

    private void ShowLensProgress()
    {
        // Reserve the green check for the frame that installs the new shape.
        float progress = lensCancel!.IsCancellationRequested ? 0 : lensProgress;
        bool shaping = angles[gaze] is not null || progress >= 1;
        footer.Update(shaping ? .99f : Math.Min(.99f, progress),
            shaping ? "Fitting lenses" : "Checking clearance", "Scan again", again, allowEarlyAction: true);
    }

    private void AdvanceLenses(Task<MaskLenses> work)
    {
        if (!work.IsCompleted)
        {
            if (angles[gaze]?.Weights != weights) ShowLensProgress();
            return;
        }

        bool superseded = lensCancel!.IsCancellationRequested;
        lensCancel.Dispose();
        lensCancel = null;
        LensWork = null;
        if (work.IsFaulted)
        {
            _ = work.Exception;
            if (!superseded)
            {
                viewer.ShowOptics(null);
                footer.Update(1, "Lens fit failed", "Scan again", again, retry: true);
                return;
            }
        }
        if (work.IsCanceled && !superseded) return; // Left the scan.
        if (!superseded) angles[workingGaze] = work.Result;
        // A new angle cancels obsolete hit tests. Changes to stiffness alone
        // can reuse a just-completed set of measurements.
        if (!superseded || angles[gaze]?.Weights != weights) UpdateLenses();
    }

    private void Actions(string label, Action action, Action? next = null, string nextLabel = "Next")
    {
        var buttons = new FlexBox { ColumnGap = 10, MinimumHeight = 46 };
        void AddButton(string title, Action click)
        {
            var button = new Button { Text = title, MinimumHeight = 46, Clicked = click,
                Variant = next is not null && click == action ? ButtonVariant.Outline : ButtonVariant.Filled };
            button[Grow] = 1;
            button[Basis] = 0;
            buttons.Add(button);
        }
        AddButton(label, action);
        if (next is not null) AddButton(nextLabel, next);
        controls.Add(buttons);
    }

    private void Landmarks()
    {
        viewer.Show();
        controls.Clear();
        controls.Add(Text("Red = bridge cutout · Green = nose pads", 14));
        controls.Add(Text("White = assumed 24 mm eye · Pinch for labels", 14));
        if (plan.NoseGuides.Any(g => g.IsPad))
            controls.Add(Text("White lines · 10 mm toward the eyes", 14));
        if (!plan.Complete) controls.Add(Text("Some landmarks lack depth coverage.", 14, color: Muted));
        bool sides = plan.Inner.Marks.Skip(1).Concat(plan.Outer.Marks.Skip(1)).All(p => p.HasValue);
        Actions("Scan again", again, !sides ? null : plan.Complete ? Trim : () => Topology(null));
    }

    private void Trim()
    {
        MaskTrim curves = MaskTrim.Create(plan, cut / 100f, pad / 100f);
        viewer.Show(curves);
        void Change()
        {
            curves = MaskTrim.Create(plan, cut / 100f, pad / 100f);
            viewer.Show(curves);
        }
        controls.Clear();
        controls.Add(Text("0% follows purple · 100% follows the guide", 14));
        if (plan.NoseGuides.Length < 4)
            controls.Add(Text("Missing guide sections stay purple.", 14, color: Muted));
        controls.Add(new TrimSlider("Bridge cutout · red", cut, v => { cut = v; Change(); }));
        controls.Add(new TrimSlider("Nose pads · green", pad, v => { pad = v; Change(); }));
        Actions("Landmarks", Landmarks, () => Topology(curves));
    }

    private void Topology(MaskTrim? curves)
    {
        if (curves is null) viewer.Show(mesh: new TempleMesh(plan));
        else viewer.Show(curves, preview: true);
        controls.Clear();
        controls.Add(Text(curves is null ? "Temple strips · missing nose depth" :
            "3 bands around the mask · 2 per eye", 15));
        controls.Add(Text("Drag to rotate · Pinch to zoom", 13, color: Muted));
        if (curves is null) Actions("Landmarks", Landmarks);
        else if (viewer.Bands is { } bands)
            Actions("Edit curves", Trim, () => Polygons(curves, bands));
        else Actions("Edit curves", Trim);
    }

    private void Polygons(MaskTrim curves, MaskBands bands)
    {
        var mesh = new TempleMesh(plan, bands);
        viewer.Show(mesh: mesh);
        controls.Clear();
        controls.Add(Text($"Mask surface · {mesh.Quads.Count} quads", 15));
        controls.Add(Text("Drag to rotate · Pinch to zoom", 13, color: Muted));
        Actions("Back to bands", () => Topology(curves), () =>
            Relax(new MaskRefinement(mesh, plan.Profile, curves), () => Polygons(curves, bands)));
    }

    private void Relax(MaskRefinement solver, Action back)
    {
        var mesh = solver.Relax(relaxTenths / 10f);
        viewer.Show(mesh: mesh);
        controls.Clear();
        string Movement()
        {
            var (all, boundary) = solver.MaxShift(mesh);
            return $"Max shift {all:0.0} mm · Rim and eyes {boundary:0.0} mm";
        }
        var movement = Text(Movement(), 14);
        controls.Add(movement);
        controls.Add(new RelaxSlider(relaxTenths, value =>
        {
            relaxTenths = value;
            mesh = solver.Relax(value / 10f);
            movement.Text = Movement();
            viewer.Show(mesh: mesh);
        }));
        Actions("Raw mesh", back, () => Fit(solver, solver.Fit(mesh), () => Relax(solver, back)));
    }

    private void Fit(MaskRefinement solver, MaskRefinement.FaceFit fit, Action back)
    {
        viewer.Show(mesh: fit.Mesh);
        controls.Clear();
        int total = fit.Mesh.Points.Length;
        controls.Add(Text($"Face fit · {total - fit.Outside} of {total} within 0.5 mm", 15));
        controls.Add(Text("Up to 3 mm travel · Edge lengths within 12%", 13, color: Muted));
        Actions("Relax quads", back, () =>
            Smooth(solver, fit, () => Fit(solver, fit, back)), "Smooth mesh");
    }

    private void Smooth(MaskRefinement solver, MaskRefinement.FaceFit fitted, Action back)
    {
        var mesh = solver.Smooth(fitted, smoothing / 100f);
        viewer.Show(mesh: mesh);
        controls.Clear();
        controls.Add(Text("Mesh smoothing · Fitted outlines locked", 14));
        controls.Add(new TrimSlider("Mesh smooth", smoothing, value =>
        {
            smoothing = value;
            mesh = solver.Smooth(fitted, value / 100f);
            viewer.Show(mesh: mesh);
        }));
        Actions("Back to fit", back, () => Preview(mesh, () => Smooth(solver, fitted, back)), "Preview on face");
    }

    private void Preview(TempleMesh mesh, Action back, bool clip = false)
    {
        viewer.Show(mesh: mesh, face: clip ? MaskReview.FaceDisplay.DepthTest : MaskReview.FaceDisplay.Overlay);
        controls.Clear();
        controls.Add(Text($"Mask on scan · {smoothing}% smoothing", 15));
        controls.Add(Text(clip ? "Skin hides parts of the mask behind it" :
            "Full overlay · Drag to rotate · Pinch to zoom", 13, color: Muted));
        Actions("Edit smoothing", back, () => Preview(mesh, back, !clip), clip ? "Full overlay" : "Show clipping");
    }
}
