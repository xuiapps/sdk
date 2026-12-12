using Xui.Core.UI;
using Xui.Core.UI.Layout;
using Xui.ToolKit.UI.Mobile.Navigation;
using static Xui.Apps.DemoApp.Pages.Layout.LayoutPreviewStyle;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

public sealed class GeometryPlannerExample : Example, INavigationAware
{
    private readonly RawPointCloudView cloud;
    private readonly Label tip = Text("Finding eye sections and nose ridge…", 15);
    private CancellationTokenSource? work;

    public GeometryPlannerExample(RawPointCloudView cloud)
    {
        this.cloud = cloud;
        Title = "Geometry planner";
        var layout = new FlexBox { FlexDirection = FlexBox.Direction.Column, Margin = 12, RowGap = 8 };
        cloud[FlexBox.Grow] = 1;
        cloud[FlexBox.Basis] = 0;
        layout.Add(cloud);
        layout.Add(Text("Gold · fitted mask     Dashed · estimated contour", 14));
        layout.Add(Text("Green · temples     Blue · cheeks and forehead", 14));
        layout.Add(Text("Amber dot · tip     Ring · closest to eye midpoint", 14));
        layout.Add(Text("Pink · 10% and 60% along the ridge toward the tip", 14));
        layout.Add(tip);
        layout.Add(Text("Drag to rotate · pinch to zoom", 14));
        Content = layout;
    }

    internal async Task ComputeAsync(int reference, Action<Action> post)
    {
        work = new();
        var token = work.Token;
        try
        {
            var plan = await Task.Run(() => cloud.BuildPlan(reference, token), token).ConfigureAwait(false);
            post(() => { if (!token.IsCancellationRequested) Show(plan); });
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    public void Show(FaceGeometryPlan plan)
    {
        cloud.ShowPlan(plan);
        if (plan.Tip is { } p)
            tip.Text = $"Tip · {Math.Abs(p.X):F0} mm {(p.X < 0 ? "left" : "right")} · {-p.Y:F0} mm down · {p.Z:F0} mm forward";
        else tip.Text = plan.Ridge.Length == 0 ? "Insufficient bridge coverage at eye level." :
            "Partial ridge · tip unconfirmed in this scan.";
    }

    public void OnNavigationStateChanged(in NavigationStateChange change)
    {
        if (change.Phase != NavigationPhase.Disappeared || change.Direction != NavigationDirection.Backward ||
            change.Role != NavigationRole.Outgoing) return;
        work?.Cancel();
        work?.Dispose();
        work = null;
    }
}
