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
    private int cut = 50, pad = 75, relaxTenths = 30, smoothing = 75;

    internal MaskStages(IImage image, MaskContours plan, Action again, bool guided = false)
    {
        this.plan = plan;
        this.again = again;
        FlexDirection = Direction.Column;
        RowGap = 12;
        Margin = 12;
        viewer = new MaskReview(image, plan);
        viewer[Grow] = 1;
        viewer[Basis] = 0;
        Add(viewer);
        Add(controls);
        if (guided) TraceScan();
        else Landmarks();
    }

    private void TraceScan()
    {
        var curves = plan.Complete ? MaskTrim.Create(plan, cut / 100f, pad / 100f) : null;
        viewer.Reveal(curves);
        controls.Clear();
        if (curves is null)
        {
            controls.Add(Text("More depth is needed around the mask.", 15));
            Actions("Scan again", again);
            return;
        }
        controls.Add(Text("Face contours", 18));
        controls.Add(Text("Drag to rotate · Pinch to zoom", 14, color: Muted));
        Actions("Scan again", again, () =>
        {
            var joins = plan.Spine!.Fit(curves);
            if (joins.Length != 2 || joins.Any(j => j.Branches.Length != 2))
            {
                controls.Clear();
                controls.Add(Text("More depth is needed around the bridge.", 15));
                Actions("Scan again", again);
                return;
            }
            var raw = new TempleMesh(plan, new MaskBands(plan, curves, joins));
            var solver = new MaskRefinement(raw, plan.Profile, curves);
            var fit = solver.Fit(solver.Relax(relaxTenths / 10f));
            Finished(solver.Smooth(fit, smoothing / 100f));
        });
    }

    private void Finished(TempleMesh mesh, bool onFace = false)
    {
        viewer.Show(mesh: mesh, face: onFace ? MaskReview.FaceDisplay.Overlay : MaskReview.FaceDisplay.Hidden);
        controls.Clear();
        controls.Add(Text("Your fitted mask", 18));
        controls.Add(Text("Drag to rotate · Pinch to zoom", 14, color: Muted));
        Actions("Edit mask", Landmarks, () => Finished(mesh, !onFace), onFace ? "Mask only" : "Show on face");
        Actions("Scan again", again);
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
