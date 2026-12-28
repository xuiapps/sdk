using System.Numerics;
using System.Runtime.InteropServices;
using Xui.Apps.DemoApp.Pages.FaceScan;
using Xui.Core.Canvas;
using Xui.Core.UI;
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
    private readonly Action? stopTracking;
    private MaskOptics? glass;
    private readonly FlexBox controls = new() { FlexDirection = Direction.Column, RowGap = 8 };
    private int cut = MaskFitting.Cut, pad = MaskFitting.Pad;
    private int relaxTenths = MaskFitting.RelaxTenths, smoothing = MaskFitting.Smoothing;
    private readonly MaskFitting? scan;
    internal Task<TempleMesh>? Pending { get; private set; }
    private float elapsed;
    private readonly MaskFooter footer = new();
    private Label? warning;

    internal MaskStages(IImage image, MaskFitting scan, Action again, Matrix4x4? pose, Action stopTracking)
        : this(image, scan.Plan, again, scan, pose) => this.stopTracking = stopTracking;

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
        controls[Shrink] = 0;
        controls[Grow] = 1;
        footer[Grow] = 1;
        footer[Basis] = 0;
        viewer.Reveal(scan, pose);
        controls[Basis] = 140;
        controls.Add(footer);
        TraceStatus();
    }

    private void TraceStatus()
    {
        if (scan!.Curves is null) footer.Update(1, "Missing face depth", "Scan again", again, retry: true);
        else footer.Update(viewer.TraceProgress, viewer.Revealing ? "Tracing face contours" : ContourStatus(),
            "Next · Fit mask", BeginFit);
    }

    private string ContourStatus()
    {
        if (!plan.Profile.Marks.TryGetValue("NoseTip", out var tip)) return "Face contours";
        var plane = scan!.Lenses.Plane;
        float gap = ScreenGuide.DefaultDistance - Vector3.Dot(tip.Point - plane.Origin, plane.Normal);
        return gap < 0 ? $"Tip past screen plane · {-gap:0.0} mm" : $"Tip to screen plane · {gap:0.0} mm";
    }

    private void BeginFit()
    {
        if (Pending is not null) return;
        footer.Update(0, "Building the mesh", "Scan again", again);
        if (scan!.Rims.All(l => l.Outline.Length == MaskLenses.Steps))
        {
            glass = new MaskOptics(scan.Lenses, scan.Rims);
            viewer.ShowOptics(glass);
        }
        Pending = scan.Start();
    }

    // Called by the same display clock that consumes the camera pose. Never
    // wait for a pass or let a fast worker flood the main queue with redraws.
    internal void Advance(float seconds, Matrix4x4? pose)
    {
        bool tracing = viewer.Revealing;
        viewer.Advance(seconds, pose);
        if (tracing) TraceStatus();
        if (Pending is not { } work) return;
        elapsed += seconds;
        if (elapsed < 1f / 15) return;
        elapsed = 0;
        bool complete = work.IsCompleted;
        if (!work.IsFaulted && !work.IsCanceled && scan!.TryRead(out var step))
        {
            footer.Update(step.Progress, step.Caption, "Scan again", again);
            viewer.Show(mesh: step.Mesh, face: MaskReview.FaceDisplay.Overlay, optics: glass, cover: step.Cover);
            return;
        }
        if (!complete) return;
        Pending = null;
        if (work.IsCompletedSuccessfully)
        {
            viewer.Show(mesh: work.Result, face: MaskReview.FaceDisplay.Overlay, optics: glass, cover: scan!.Cover);
            if (scan!.Loft is null)
                footer.Update(1, "Insufficient lens clearance", "Scan again", again, retry: true);
            else
                footer.Update(1, "Your fitted mask", "Next · Build headset", BuildHeadset);
        }
        else
        {
            footer.Update(1, work.Exception?.GetBaseException() is InvalidDataException
                ? "Missing bridge depth" : "Mask fitting failed", "Scan again", again, retry: true);
        }
    }

    private static string ClearanceMessage(NoseCover cover) =>
        $"Nose needs {MathF.Ceiling(cover.Shortfall * 10 - .001f) / 10:0.0} mm more screen clearance";

    private void BuildHeadset()
    {
        viewer.ShowOptics(new MaskOptics(scan!.Lenses, scan.Rims, scan.Loft));
        if (viewer.Cover is { Shortfall: > 0 } cover)
        {
            warning = Text(ClearanceMessage(cover),
                14, FontWeight.SemiBold, new Color(0xC92332FF));
            warning.HorizontalAlignment = HorizontalAlignment.Center;
            controls.Add(warning);
            controls[Basis] = 170;
        }
        footer.Update(1, "Headset assembly", "Inspect model", Inspect);
    }

    private void Inspect()
    {
        stopTracking!();
        viewer.Inspect();
        controls.Clear();
        var distances = new FlexBox { ColumnGap = 6, MinimumHeight = 44 };
        int distance = ScreenGuide.DefaultDistance;
        int suggested = scan!.Cover?.SuggestedDistance(scan.Lenses.Plane) ?? distance;
        var choices = new FlexBox { ColumnGap = 6, MinimumHeight = 44 };
        var dimensions = Text("", 14);
        dimensions.HorizontalAlignment = HorizontalAlignment.Center;
        var selected = ScreenGuide.ProMax;
        var mode = Inspection.Shell;
        var toggle = new ScreenChoice();
        void Refresh()
        {
            viewer.SelectScreen(mode == Inspection.Mask ? null : selected, mode == Inspection.Shell, distance);
            bool clipped = viewer.Cover is { Shortfall: > 0 };
            if (warning != null) warning.Text = clipped ? ClearanceMessage(viewer.Cover!) : "";
            controls[Basis] = warning is null ? 282 : 308;
            foreach (var i in Enumerable.Range(0, distances.Count))
            {
                var choice = (ScreenChoice)distances[i];
                choice.Selected = distance == (i == 0 ? ScreenGuide.DefaultDistance : suggested);
                choice.InvalidateRender();
            }
            const string help = "Drag to rotate · Pinch to zoom";
            if (mode != Inspection.Shell)
                footer.Update(1, help, "Show shell", () => { mode = Inspection.Shell; Refresh(); });
            else if (viewer.Shell == null)
                footer.Update(1, help, "Scan again", again);
            else
                footer.Update(1, help, "View finish", Finish);
            dimensions.Text = mode switch
            {
                Inspection.Mask => "Fitted mask and lenses",
                Inspection.Shell when viewer.Shell is null => "Incomplete shell · showing guides",
                _ => $"{selected.Width:0.#} × {selected.Height:0.#} mm · {distance} mm from lens plane"
            };
            toggle.Text = mode switch
            {
                Inspection.Shell => "Guides",
                Inspection.Guides => "Mask",
                _ => "Shell"
            };
            for (int i = 0; i < choices.Count; i++)
            {
                var button = (ScreenChoice)choices[i];
                button.Selected = button.Phone == selected && mode != Inspection.Mask;
                button.InvalidateRender();
            }
        }
        foreach (var phone in new ScreenGuide.Phone?[] { ScreenGuide.ProMax, ScreenGuide.Pro, null })
        {
            var button = phone == null ? toggle : new ScreenChoice(phone);
            button.Text = phone?.Name ?? "Guides";
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            button.VerticalAlignment = VerticalAlignment.Stretch;
            button.Clicked = () =>
            {
                if (phone is { } display)
                {
                    selected = display;
                    if (mode == Inspection.Mask) mode = Inspection.Shell;
                }
                else mode = mode switch
                {
                    Inspection.Shell => Inspection.Guides,
                    Inspection.Guides => Inspection.Mask,
                    _ => Inspection.Shell
                };
                Refresh();
            };
            button[Grow] = phone.HasValue ? 3 : 2;
            button[Basis] = 0;
            choices.Add(button);
        }
        void Finish()
        {
            viewer.Finish();
            controls.Clear();
            controls[Basis] = 140;
            controls.Add(footer);
            footer.Update(1, "Finished headset", "Scan again", again);
        }
        foreach (var value in new[] { ScreenGuide.DefaultDistance, suggested }.Distinct())
        {
            var button = new ScreenChoice
            {
                Text = value == suggested ? $"Nose fit · {value} mm" : $"Default · {value} mm",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Clicked = () => { distance = value; Refresh(); }
            };
            button[Grow] = 1;
            button[Basis] = 0;
            distances.Add(button);
        }
        controls.Add(choices);
        controls.Add(distances);
        controls.Add(dimensions);
        if (warning != null) controls.Add(warning);
        controls.Add(footer);
        Refresh();
    }

    private enum Inspection { Shell, Guides, Mask }

    private sealed class ScreenChoice(ScreenGuide.Phone? phone = null) : Button
    {
        internal ScreenGuide.Phone? Phone { get; } = phone;
        internal bool Selected { get; set; }

        protected override void RenderCore(IContext ctx)
        {
            ctx.BeginPath(); ctx.RoundRect(Frame, 22);
            ctx.SetFill(Selected ? Blue : PaleBlue); ctx.Fill();
            ctx.TextAlign = TextAlign.Center;
            ctx.TextBaseline = TextBaseline.Middle;
            ctx.SetFont(new Font(14, "Inter", FontWeight.SemiBold));
            ctx.SetFill(Selected ? Colors.White : Blue);
            ctx.FillText(Text, Frame.Center);
        }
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
