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
    private readonly Label status = Text("Finding face landmarks…", 15);
    private readonly VerticalStack actions = new();
    private CancellationTokenSource? work, refinement;
    private Action<Action>? post;
    private FaceGeometryPlan? plan;
    private FaceQuadMesh? interpolated, projected;
    private FaceQuadMesh relaxed = FaceQuadMesh.Empty;
    private enum Stage { Controls, Refinement, Surface }
    private Stage stage;

    public GeometryPlannerExample(RawPointCloudView cloud)
    {
        this.cloud = cloud;
        Title = "Geometry planner";
        var layout = new FlexBox { FlexDirection = FlexBox.Direction.Column, Margin = 12, RowGap = 8 };
        layout.Add(cloud);
        layout.Add(status);
        layout.Add(actions);
        layout.Add(Text("Drag to rotate · pinch to zoom", 14));
        Content = layout;
    }

    protected override Size MeasureCore(Size available, IMeasureContext context)
    {
        var height = System.Runtime.InteropServices.NFloat.Clamp((available.Width - 24) * 9 / 16, 100, 260);
        if (cloud.MinimumHeight != height) cloud.MinimumHeight = cloud.MaximumHeight = height;
        return base.MeasureCore(available, context);
    }

    internal async Task ComputeAsync(int reference, Action<Action> post)
    {
        this.post = post;
        work = new();
        var token = work.Token;
        try
        {
            var result = await Task.Run(() => cloud.BuildPlan(reference, token), token).ConfigureAwait(false);
            post(() => { if (!token.IsCancellationRequested) Show(result); });
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    public void Show(FaceGeometryPlan geometry)
    {
        CancelRefinement();
        plan = geometry;
        stage = Stage.Controls;
        relaxed = plan.Controls;
        interpolated = null;
        projected = null;
        cloud.ShowPlan(plan, relaxed, null, false);
        actions.Clear();
        status.Text = relaxed.Quads.Length > 0 ? $"Control mesh · {relaxed.Quads.Length} quads" : "Too few neighboring landmarks to form a quad.";
        if (relaxed.Quads.Length > 0) NextButton();
    }

    private void NextButton() => actions.Add(new Button { Id = "Geometry.Next", Text = "Next",
        HorizontalAlignment = HorizontalAlignment.Stretch, MinimumHeight = 44, Clicked = Next });

    private void Next()
    {
        if (plan is null || stage == Stage.Surface) return;
        actions.Clear();
        if (stage == Stage.Controls)
        {
            stage = Stage.Refinement;
            actions.Add(new RefinementSlider(value => _ = RefineAsync(value)) { Id = "Geometry.Relaxation" });
            NextButton();
            _ = RefineAsync(0);
        }
        else
        {
            stage = Stage.Surface;
            status.Text = "Projecting surface…";
            if (interpolated is { } mesh) _ = ProjectAsync(plan, mesh);
        }
    }

    private void CancelRefinement()
    {
        refinement?.Cancel();
        refinement?.Dispose();
        refinement = null;
    }

    private async Task RefineAsync(int value)
    {
        if (plan is not { } current) return;
        CancelRefinement();
        refinement = new();
        var token = refinement.Token;
        interpolated = null;
        status.Text = "Interpolating mesh…";
        (FaceQuadMesh Controls, FaceQuadMesh Surface) Build()
        {
            var controls = current.Relax(value / 100f, token);
            return (controls, controls.Interpolate());
        }
        try
        {
            var result = post is null ? Build() : await Task.Run(Build, token).ConfigureAwait(false);
            void Apply()
            {
                if (token.IsCancellationRequested) return;
                (relaxed, interpolated) = result;
                if (stage == Stage.Surface) _ = ProjectAsync(current, result.Surface);
                else
                {
                    cloud.ShowPlan(current, relaxed, interpolated, false);
                    status.Text = "Topology refinement · 4 × 4 per quad";
                }
            }
            if (post is null) Apply(); else post(Apply);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    private async Task ProjectAsync(FaceGeometryPlan current, FaceQuadMesh mesh)
    {
        if (refinement is null) return;
        var token = refinement.Token;
        try
        {
            var result = post is null ? current.ProjectInterpolated(mesh, token) :
                await Task.Run(() => current.ProjectInterpolated(mesh, token), token).ConfigureAwait(false);
            void Apply()
            {
                if (token.IsCancellationRequested) return;
                projected = result;
                cloud.ShowPlan(current, relaxed, result, true);
                status.Text = result.Quads.Length == 0 ? "Insufficient depth to project these quads." :
                    $"Projected surface · {result.Quads.Length} quads";
                if (result.Quads.Length > 0) actions.Add(new MeshSmoothingSlider(Smooth) { Id = "Geometry.MeshSmooth" });
            }
            if (post is null) Apply(); else post(Apply);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    private void Smooth(int value)
    {
        if (plan is not null && projected is not null)
            cloud.ShowPlan(plan, relaxed, projected.Smooth(value / 100f), true);
    }

    public void OnNavigationStateChanged(in NavigationStateChange change)
    {
        if (change.Phase != NavigationPhase.Disappeared || change.Direction != NavigationDirection.Backward ||
            change.Role != NavigationRole.Outgoing) return;
        CancelRefinement();
        work?.Cancel();
        work?.Dispose();
        work = null;
    }
}
