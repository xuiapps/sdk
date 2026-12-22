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

    private readonly MaskReview viewer;
    private readonly MaskContours plan;
    private readonly Action again;
    private readonly Action<Action> post;
    private readonly CancellationToken token;
    private readonly FlexBox controls = new() { FlexDirection = Direction.Column, RowGap = 8 };
    private int cut = 50, pad = 50, smoothing = 50;

    internal MaskStages(IImage image, MaskContours plan, Action again, Action<Action> post, CancellationToken token)
    {
        this.plan = plan;
        this.again = again;
        this.post = post;
        this.token = token;
        FlexDirection = Direction.Column;
        RowGap = 12;
        Margin = 12;
        viewer = new MaskReview(image, plan);
        viewer[Grow] = 1;
        viewer[Basis] = 0;
        Add(viewer);
        Add(controls);
        Landmarks();
    }

    private void Actions(string label, Action action, Action? next = null)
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
        if (next is not null) AddButton("Next", next);
        controls.Add(buttons);
    }

    private void Landmarks()
    {
        viewer.Show();
        controls.Clear();
        controls.Add(Text("Red = bridge cutout · Green = nose pads", 14));
        controls.Add(Text("White = assumed 24 mm eye · Pinch for labels", 14));
        if (plan.NoseGuides.Count(g => g.IsPad) == 2)
        {
            var labels = plan.Eyes.OrderBy(e => e.Side).Select(eye =>
            {
                var point = plan.NoseGuides.Single(g => g.IsPad && g.Side == eye.Side).Center;
                float length = System.Numerics.Vector3.Distance(point, SkinCurves.Closest(point, eye.Loop));
                return $"{(eye.Side < 0 ? "RNP" : "LNP")} {length:F2} mm";
            });
            controls.Add(Text("To purple · " + string.Join(" · ", labels), 14));
        }
        if (!plan.Complete) controls.Add(Text("Some landmarks lack depth coverage.", 14, color: Muted));
        Actions("Scan again", again, plan.Complete ? Trim : null);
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
        Actions("Landmarks", Landmarks, () => _ = Build("Fitting the contact surface…",
            () => new ContactMesh(plan.Profile, curves, token), Topology, Trim));
    }

    private void Topology(ContactMesh mesh)
    {
        mesh.SetSmoothing(0);
        viewer.Show(mesh: mesh, wireframe: true);
        controls.Clear();
        controls.Add(Text($"Raw topology · {mesh.Faces.Count:N0} triangles · {MaskGrid.Step:F1} mm grid", 15));
        controls.Add(Text("Drag to rotate · pinch to inspect polygons", 14, color: Muted));
        if (mesh.Estimated > 0)
            controls.Add(Text($"Interpolated {100f * mesh.Estimated / mesh.Points.Length:F1}% across depth gaps", 14, color: Muted));
        Actions("Edit curves", Trim, () => Smooth(mesh));
    }

    private void Smooth(ContactMesh mesh)
    {
        void Apply(int value)
        {
            smoothing = value;
            mesh.SetSmoothing(value);
            viewer.Show(mesh: mesh);
        }
        Apply(smoothing);
        controls.Clear();
        controls.Add(Text("Smooth the surface before rounding the rims", 14));
        controls.Add(new TrimSlider("Mesh smoothing", smoothing, Apply));
        Actions("Raw topology", () => Topology(mesh), () => _ = Build("Rounding the rims…",
            mesh.WithRims, detailed =>
            {
                viewer.Show(mesh: detailed);
                controls.Clear();
                controls.Add(Text("Rounded contact surface · Drag and pinch", 14));
                Actions("Edit smoothing", () => Smooth(mesh));
            }, () => Smooth(mesh)));
    }

    private async Task Build(string status, Func<ContactMesh> build, Action<ContactMesh> show, Action back)
    {
        controls.Clear();
        controls.Add(Text(status, 15));
        try
        {
            var mesh = await Task.Run(build, token).ConfigureAwait(false);
            post(() => { if (!token.IsCancellationRequested) show(mesh); });
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception e)
        {
            post(() =>
            {
                if (token.IsCancellationRequested) return;
                controls.Clear();
                controls.Add(Text(e is InvalidDataException ? e.Message : "Couldn’t fit the contact surface.", 14));
                Actions("Back", back);
            });
        }
    }
}
