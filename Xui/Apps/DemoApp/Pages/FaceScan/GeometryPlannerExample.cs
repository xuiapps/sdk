using Xui.Core.UI;
using Xui.Core.UI.Layout;
using Xui.ToolKit.UI.Mobile.Navigation;
using Xui.ToolKit.UI.Widgets;
using static Xui.Apps.DemoApp.Pages.Layout.LayoutPreviewStyle;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

public sealed class GeometryPlannerExample : Example, INavigationAware
{
    private readonly RawPointCloudView cloud;
    private readonly Label tip = Text("Finding eye sections and nose ridge…", 15);
    private CancellationTokenSource? work;
    private FaceGeometryPlan? geometry;
    private bool contours = true;
    private readonly Label legend = Text("", 14);
    private readonly Label detail = Text("", 14);
    private readonly Button switchView = new() { MinimumHeight = 44 };

    public GeometryPlannerExample(RawPointCloudView cloud)
    {
        this.cloud = cloud;
        Title = "Geometry planner";
        var layout = new FlexBox { FlexDirection = FlexBox.Direction.Column, Margin = 12, RowGap = 8 };
        cloud[FlexBox.Grow] = 1;
        cloud[FlexBox.Basis] = 0;
        layout.Add(cloud);
        layout.Add(legend);
        layout.Add(detail);
        layout.Add(tip);
        layout.Add(Text("Drag to rotate · pinch to zoom", 14));
        switchView.Clicked = () => ShowContours(!contours);
        layout.Add(switchView);
        ShowContours(true);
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
        geometry = plan;
        cloud.ShowPlan(plan);
        ShowContours(contours);
        if (plan.Tip is { } p)
            tip.Text = $"Tip · {Math.Abs(p.X):F0} mm {(p.X < 0 ? "left" : "right")} · {-p.Y:F0} mm down · {p.Z:F0} mm forward";
        else tip.Text = plan.Ridge.Length == 0 ? "Insufficient bridge coverage at eye level." :
            "Partial ridge · tip unconfirmed in this scan.";
    }

    public void ShowContours(bool show)
    {
        contours = show;
        cloud.ShowContours(show);
        switchView.Text = show ? "Show mask wireframe" : "Show ellipse contours";
        legend.Text = show ? "Aqua · 20–100%    Gold · inner    Dashed · estimated" :
            "Gold · fitted mask     Dashed · estimated contour";
        if (!show) { detail.Text = "Green · temples    Blue · cheeks and forehead"; return; }
        var readings = geometry?.Contours.Arcs
            .Where(a => (a.FromStation, a.ToStation) is (2, 3) or (5, 6))
            .OrderByDescending(a => a.FromStation)
            .Select(a => a.FromStation == 2 ? $"R {a.FromRadius:F0} → {a.ToRadius:F0}" :
                $"L {a.ToRadius:F0} → {a.FromRadius:F0}").ToArray();
        detail.Text = readings is { Length: > 0 } ? "Magenta · outer oval    " + string.Join("    ", readings) + " mm" :
            "Magenta · outer oval";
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
