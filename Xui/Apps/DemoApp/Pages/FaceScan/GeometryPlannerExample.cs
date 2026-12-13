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
    private FaceQuadMesh? projected;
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
            if (projected is not null) DisplayProjection();
            else status.Text = "Projecting surface…";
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
        projected = null;
        status.Text = "Projecting surface…";
        (FaceQuadMesh Controls, FaceQuadMesh Surface) Build()
        {
            var controls = current.Relax(value / 100f, token);
            return (controls, current.Project(controls, token));
        }
        try
        {
            var result = post is null ? Build() : await Task.Run(Build, token).ConfigureAwait(false);
            void Apply()
            {
                if (token.IsCancellationRequested) return;
                (relaxed, projected) = result;
                DisplayProjection();
            }
            if (post is null) Apply(); else post(Apply);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    private void DisplayProjection()
    {
        if (plan is null || projected is null) return;
        bool final = stage == Stage.Surface;
        cloud.ShowPlan(plan, relaxed, projected, final);
        status.Text = projected.Quads.Length == 0 ? "Insufficient depth to project these quads." :
            final ? $"Projected surface · {projected.Quads.Length} quads" : "Topology refinement · 4 × 4 per quad";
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
