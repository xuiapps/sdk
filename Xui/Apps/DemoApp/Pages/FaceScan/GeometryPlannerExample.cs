using System.Numerics;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Core.UI.Layout;
using Xui.ToolKit.UI.Mobile.Navigation;
using Xui.ToolKit.UI.Widgets;
using static Xui.Apps.DemoApp.Pages.Layout.LayoutPreviewStyle;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

public sealed class GeometryPlannerExample : Example, INavigationAware
{
    private readonly RawPointCloudView cloud;
    private readonly ScanSettings settings;
    private readonly Label status = Text("Finding face landmarks…", 15);
    private readonly VerticalStack actions = new();
    private CancellationTokenSource? work, refinement;
    private Action<Action>? post;
    private FaceGeometryPlan? plan;
    private Vector3[][]? sightlines;
    private FaceQuadMesh? interpolated, projected, smoothed, shell;
    private FaceQuadMesh relaxed = FaceQuadMesh.Empty;
    private ScanStage stage = ScanStage.Controls;
    internal Action<ScanStage>? Navigate { get; init; }
    internal Action<ScanStage>? Ready { get; init; }
    public Action<bool, FaceQuadMesh>? Export { get; init; }

    public GeometryPlannerExample(RawPointCloudView cloud, ScanSettings? settings = null)
    {
        this.cloud = cloud;
        this.settings = settings ?? new();
        Title = "Geometry planner";
        var layout = new ScanPanel(cloud);
        layout.Add(status); layout.Add(actions);
        layout.Add(Text("Drag to rotate · pinch to zoom", 14));
        Content = layout;
    }

    internal async Task ComputeAsync(int reference, Action<Action> post)
    {
        this.post = post;
        work = new();
        var token = work.Token;
        try
        {
            var result = await Task.Run(() => cloud.BuildPlan(reference, token), token).ConfigureAwait(false);
            post(() => { if (!token.IsCancellationRequested) SetPlan(result, stage); });
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    public void Show(FaceGeometryPlan geometry) => SetPlan(geometry, ScanStage.Controls);

    private void SetPlan(FaceGeometryPlan geometry, ScanStage target)
    {
        plan = geometry;
        interpolated = projected = smoothed = shell = null;
        Open(target);
    }

    private void Button(string text, string id, Action click) => actions.Add(new Button
    { Text = text, Id = id, MinimumHeight = 44, Margin = (6, 0), HorizontalAlignment = HorizontalAlignment.Stretch, Clicked = click });

    public void Open(ScanStage next)
    {
        stage = next;
        actions.Clear();
        if (plan is null) return;
        if (stage == ScanStage.Controls)
        {
            Cancel(ref refinement);
            cloud.ShowPlan(plan, plan.Controls, null, stage);
            status.Text = plan.NoseAnchors.HasValue ? $"Control mesh · {plan.Controls.Quads.Length} quads" :
                "Nose ridge incomplete · retake the front pose";
            if (plan.Controls.Quads.Length > 0) NextButton();
            return;
        }
        if (stage == ScanStage.Relax)
            actions.Add(new RefinementSlider(v => { settings.Relaxation = v; interpolated = projected = smoothed = null; _ = UpdateAsync(); },
                settings.Relaxation) { Id = "Geometry.Relaxation" });
        else if (stage == ScanStage.Smooth)
            actions.Add(new MeshSmoothingSlider(v => { settings.Smoothing = v; smoothed = null; _ = UpdateAsync(); },
                settings.Smoothing) { Id = "Geometry.MeshSmooth" });
        else if (stage == ScanStage.Shell)
            actions.Add(new ThicknessSlider(v => { settings.ThicknessStep = v; _ = UpdateAsync(); },
                settings.ThicknessStep) { Id = "Geometry.Thickness" });
        else if (stage == ScanStage.Lens)
        {
            var adjustment = new FlexBox { ColumnGap = 6, MinimumHeight = 150 };
            var pad = new EyePositionPad(settings.EyeOffset, v => { settings.EyeOffset = v; UpdateLens(); })
                { Id = "Geometry.EyePosition" };
            pad[FlexBox.Grow] = 4; pad[FlexBox.Basis] = 0;
            var sliders = new VerticalStack();
            sliders[FlexBox.Grow] = 5; sliders[FlexBox.Basis] = 0;
            adjustment.Add(pad); adjustment.Add(sliders);
            actions.Add(adjustment);
            sliders.Add(new GazeSlider(v => { settings.GazeDownDegrees = v; UpdateLens(); },
                settings.GazeDownDegrees) { Id = "Geometry.Gaze" });
            sliders.Add(new LensDistanceSlider(v => { settings.LensDistanceMm = v; UpdateLens(); },
                settings.LensDistanceMm) { Id = "Geometry.LensDistance" });
            sliders.Add(new LensDiameterSlider(v => { settings.LensDiameterMm = v; UpdateLens(); },
                settings.LensDiameterMm) { Id = "Geometry.LensDiameter" });
            var mode = new FlexBox { Margin = (4, 0, 0, 0), FlexAlignItems = FlexBox.AlignItems.Center };
            mode.Add(new Toggle
            {
                Id = "Geometry.Symmetry", IsOn = settings.SymmetricLenses,
                Changed = on => { settings.SymmetricLenses = on; UpdateLens(); }
            });
            var caption = Text("Symmetric lenses", 14);
            caption.Margin = (0, 0, 0, 10);
            caption.VerticalAlignment = VerticalAlignment.Middle;
            caption[FlexBox.Grow] = 1;
            mode.Add(caption);
            mode.Add(new Button { Id = "Geometry.ResetEyes", Text = "Reset eyes",
                Variant = ButtonVariant.Text, FontSize = 13, Clicked = pad.Reset });
            actions.Add(mode);
        }
        _ = UpdateAsync();
    }

    private void UpdateLens()
    {
        if (stage != ScanStage.Lens || shell is null || sightlines is null) return;
        var pair = cloud.ShowLens(settings, sightlines);
        if (pair is null) return;
        status.Text = pair.RadiusMm == 0 ? "Increase diameter to show lenses"
            : pair.Left.Blocked || pair.Right.Blocked ? "Center sightline blocked · adjust gaze"
            : pair.Symmetric ? "Symmetric · shorter limit from either eye"
            : "Asymmetric · gray mirrors the opposite lens";
    }

    private void NextButton()
    {
        Ready?.Invoke(stage + 1);
        if (actions.Count > (stage is ScanStage.Controls or ScanStage.Preview ? 0 : 1)) return;
        Button("Next", "Geometry.Next", () => (Navigate ?? Open)(stage + 1));
    }

    private async Task UpdateAsync()
    {
        if (plan is not { } current) return;
        Cancel(ref refinement);
        refinement = new();
        var token = refinement.Token;
        var target = stage;
        int radius = settings.CloudRadius;
        Vector3[][]? lensPoints = null;
        int relaxation = settings.Relaxation;
        var controls = relaxed;
        var grid = interpolated;
        var hit = projected;
        var smooth = smoothed;
        float strength = settings.Smoothing / 100f, thickness = settings.ThicknessMm;
        shell = null;
        void Build()
        {
            if (grid is null)
            {
                controls = current.Relax(relaxation / 100f, token);
                grid = controls.Interpolate();
            }
            if (target >= ScanStage.Smooth)
            {
                hit ??= current.ProjectInterpolated(grid, token);
                smooth ??= hit.Smooth(strength);
            }
            // A separate high-confidence grid keeps weak neighbors out of lens fitting
            // without changing the clouds used for alignment, display or mask controls.
            if (target == ScanStage.Lens) lensPoints = cloud.PrepareSightlines(radius, token);
        }
        try
        {
            status.Text = target == ScanStage.Relax ? "Interpolating mesh…" : "Updating surface…";
            if (post is null) Build(); else await Task.Run(Build, token).ConfigureAwait(false);
            void Apply()
            {
                if (token.IsCancellationRequested) return;
                sightlines = lensPoints;
                (relaxed, interpolated, projected, smoothed) = (controls, grid, hit, smooth);
                if (target >= ScanStage.Shell && smooth is not null) shell = MaskShell.Extrude(smooth, thickness);
                var mesh = target >= ScanStage.Shell ? shell : target == ScanStage.Smooth ? smooth : grid;
                cloud.ShowPlan(current, controls, mesh, target);
                status.Text = target switch
                {
                    ScanStage.Relax => "Topology refinement · 4 × 4 per quad",
                    ScanStage.Shell => $"Rounded shell · {thickness:F1} mm",
                    ScanStage.Preview => $"Mask preview · {thickness:F1} mm",
                    _ => $"Projected surface · {mesh?.Quads.Length} quads",
                };
                if (mesh is null || mesh.Quads.Length == 0) { status.Text = "Insufficient measured surface."; return; }
                if (target == ScanStage.Lens) UpdateLens();
                else if (target != ScanStage.Shell) NextButton();
                else if (actions.Count == 1)
                {
                    Ready?.Invoke(ScanStage.Preview);
                    Button("Download surface (OBJ)", "Geometry.DownloadSurface", () => { if (smoothed is { } m) Export?.Invoke(false, m); });
                    Button("Download shell (STL)", "Geometry.DownloadStl", () => { if (shell is { } m) Export?.Invoke(true, m); });
                }
            }
            if (post is null) Apply(); else post(Apply);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    private static void Cancel(ref CancellationTokenSource? source)
    { source?.Cancel(); source?.Dispose(); source = null; }

    internal void Close() { Cancel(ref refinement); Cancel(ref work); }

    public void OnNavigationStateChanged(in NavigationStateChange change)
    {
        if (change.Phase == NavigationPhase.Disappeared && change.Direction == NavigationDirection.Backward &&
            change.Role == NavigationRole.Outgoing) Close();
    }
}
