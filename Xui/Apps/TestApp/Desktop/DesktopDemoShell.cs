using Xui.Apps.TestApp.Pages;
using Xui.Core.Canvas;
using Xui.Core.DI;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.DevKit.UI.Mobile.Navigation;
using NFloat = System.Runtime.InteropServices.NFloat;

namespace Xui.Apps.TestApp.Desktop;

/// <summary>Desktop navigation keeps demos alive while detaching inactive view trees.</summary>
public sealed class DesktopDemoShell : ViewCollection, IExampleNavigation
{
    public const int TitleHeight = 56;
    private readonly VerticalStack links = new();
    private readonly ScrollView sidebar;
    private readonly DesktopNavButton overview;
    private readonly DesktopBreadcrumbLink back;
    private readonly DesktopBreadcrumbLink parentCrumb;
    private readonly DesktopFrameRate? frameRate;
    private string fpsText = "— FPS";
    private string currentCrumb = "";
    private NFloat crumbWidth;
    private NFloat crumbY;
    private NFloat parentWidth;
    private readonly Dictionary<string, DesktopNavButton> buttons = new();
    private readonly Dictionary<string, Example> pages = new();
    private readonly Stack<Example> history = new();
    private readonly View home;
    private View active;
    private DesktopDemo? selected;
    private NFloat railWidth;
    private Rect workspace;
    private bool populated;
    public string SelectedDemoId => selected?.Id ?? "Overview";

    public DesktopDemoShell(DesktopFrameRate? frameRate = null)
    {
        this.frameRate = frameRate;
        Id = "DesktopDemoShell";
        overview = new DesktopNavButton { Id = "Overview", Text = "Overview", Icon = MobileDemoIcon.Grid, IsSelected = true, Clicked = ShowOverview };
        links.Add(overview);
        Add(sidebar = new ScrollView { Id = "DesktopSidebar", Content = links });
        back = new DesktopBreadcrumbLink { Id = "Back", Text = "DEMOS", Clicked = ShowOverview, MinimumHeight = 28, MaximumHeight = 28 };
        parentCrumb = new DesktopBreadcrumbLink { Id = "Breadcrumb.Parent", Clicked = PopExample, MinimumHeight = 28, MaximumHeight = 28 };
        Add(active = home = new DesktopOverview(SelectDemo));
    }

    protected override void OnActivate()
    {
        base.OnActivate();
        if (populated) return;
        populated = true;
        string? group = null;
        var platform = (GetService(typeof(IDeviceInfo)) as IDeviceInfo)?.Platform;
        foreach (var demo in DesktopDemoCatalog.All)
        {
            if (demo.Platform is { } required && platform != required) continue;
            if (group != demo.Group)
            {
                group = demo.Group;
                links.Add(new Label { Text = group, FontFamily = "Inter", FontSize = 10,
                    FontWeight = FontWeight.SemiBold, TextColor = DesktopStyle.Muted, Margin = (22, 12, 8, 12) });
            }
            var button = new DesktopNavButton { Id = demo.Id, Text = demo.Title, Icon = demo.Icon,
                Clicked = () => SelectDemo(demo.Id), Margin = (1, 0) };
            buttons.Add(demo.Id, button);
            links.Add(button);
        }
    }

    public void SelectDemo(string id)
    {
        var demo = DesktopDemoCatalog.All.FirstOrDefault(d => d.Id == id);
        if (demo is null || !buttons.ContainsKey(id)) return;
        if (selected == demo && history.Count == 0) return;
        selected = demo;
        history.Clear();
        if (!pages.TryGetValue(id, out var page))
        {
            page = demo.Create();
            PrepareDesktop(page);
            pages.Add(id, page);
        }
        Show(page);
    }

    internal static void PrepareDesktop(View view)
    {
        if (view is IDesktopExamplePresentation presentation) presentation.UseDesktopPresentation();
        if (view is ExampleCardCarousel carousel) { carousel.UseDesktopPresentation(); return; }
        for (var i = 0; i < view.Count; i++) PrepareDesktop(view[i]);
    }

    public void ShowOverview()
    {
        selected = null;
        history.Clear();
        Show(home);
    }

    public void PopExample()
    {
        if (history.TryPop(out var page)) Show(page);
        else ShowOverview();
    }

    public void PushExamplePage<TPage>() where TPage : Example, new() => PushExamplePage(new TPage());
    public void PushExamplePage(Example page)
    {
        if (active is Example previous) history.Push(previous);
        PrepareDesktop(page);
        Show(page);
    }

    private void Show(View page)
    {
        if (ReferenceEquals(active, page)) return;
        Notify(active, NavigationPhase.Disappeared, NavigationRole.Outgoing);
        Remove(active);
        active = page;
        if (selected is null && back.Parent is not null) Remove(back);
        else if (selected is not null && back.Parent is null) Add(back);
        if (history.Count == 0 && parentCrumb.Parent is not null) Remove(parentCrumb);
        else if (history.Count > 0 && parentCrumb.Parent is null) Add(parentCrumb);
        Add(active);
        Notify(active, NavigationPhase.Appeared, NavigationRole.Incoming);
        overview.IsSelected = selected is null;
        foreach (var (id, button) in buttons) button.IsSelected = id == selected?.Id;
        parentCrumb.Text = selected?.Title.ToUpperInvariant() ?? "DEMOS";
        currentCrumb = (history.Count > 0 && active is Example detail ? detail.Title : selected?.Title ?? "").ToUpperInvariant();
        Invalidate();
    }

    private static void Notify(View page, NavigationPhase phase, NavigationRole role)
    {
        if (page is INavigationAware aware)
            aware.OnNavigationStateChanged(new(phase, NavigationDirection.None, role, 1, false));
    }

    public void ObserveFrame(TimeSpan timestamp)
    {
        if (frameRate?.Observe(timestamp) == true)
        {
            fpsText = frameRate.FramesPerSecond is { } fps ? $"{fps} FPS" : "— FPS";
            InvalidateRender();
        }
    }

    public bool IsTitleBarControl(Point point) =>
        back.Parent is not null && back.Frame.Contains(point) ||
        parentCrumb.Parent is not null && parentCrumb.Frame.Contains(point);

    protected override Size MeasureCore(Size available, IMeasureContext context)
    {
        railWidth = available.Width < 760 ? 184 : 224;
        sidebar.Measure((railWidth - 20, NFloat.Max(0, available.Height - TitleHeight - 44)), context);
        context.SetFont(new Font(11, "Inter", FontWeight.SemiBold));
        parentWidth = context.MeasureText(parentCrumb.Text).Size.Width + 16;
        back.Measure((62, 28), context);
        parentCrumb.Measure((parentWidth, 28), context);
        active.Measure((NFloat.Max(1, available.Width - railWidth - 6), NFloat.Max(1, available.Height - TitleHeight - 82)), context);
        return available;
    }

    protected override void ArrangeCore(Rect rect, IMeasureContext context)
    {
        sidebar.Arrange((rect.X + 10, rect.Y + TitleHeight + 12, railWidth - 20, NFloat.Max(0, rect.Height - TitleHeight - 44)), context);
        workspace = new(rect.X + railWidth + 3, rect.Y + TitleHeight + 3,
            NFloat.Max(1, rect.Width - railWidth - 6), NFloat.Max(1, rect.Height - TitleHeight - 6));
        // Narrow windows use the second title-bar row for the breadcrumb.
        crumbY = rect.Y + (rect.Width < 1100 ? 28 : 14);
        crumbWidth = NFloat.Max(0, rect.Width < 1100 ? rect.Width - railWidth - 28 : rect.Width / 2 - railWidth - 122);
        back.Arrange((rect.X + railWidth + 16, crumbY, 62, 28), context);
        parentCrumb.Arrange((back.Frame.Right + 16, crumbY, NFloat.Min(parentWidth, NFloat.Max(0, crumbWidth - 90)), 28), context);
        active.Arrange((workspace.X, workspace.Y + 76, workspace.Width, NFloat.Max(1, workspace.Height - 76)), context);
    }

    protected override void RenderCore(IContext ctx)
    {
        var rect = Frame;
        var platform = (GetService(typeof(IDeviceInfo)) as IDeviceInfo)?.Platform;
        NFloat logoX = rect.X + (platform == DevicePlatform.MacOS ? 88 : 20);
        ctx.Save(); ctx.Translate((logoX, rect.Y + 17)); ctx.Scale((0.375f, 0.375f)); XuiLogo.Instance.Render(ctx); ctx.Restore();
        DesktopStyle.Text(ctx, "Xui", (logoX + 33, rect.Y + 19), 16, weight: FontWeight.SemiBold);
        var titleY = rect.Y + (rect.Width < 1100 ? 9 : 23);
        ctx.SetFont(new Font(10, "Inter", FontWeight.SemiBold));
        var titleWidth = ctx.MeasureText("THE INTERACTIVE GALLERY").Size.Width;
        DesktopStyle.Text(ctx, "THE INTERACTIVE GALLERY", (rect.Center.X - titleWidth / 2, titleY), 10, DesktopStyle.Muted, FontWeight.SemiBold);
        if (frameRate is not null)
        {
            // Windows reserves the far-right title area for its native caption buttons.
            var right = rect.Right - (platform == DevicePlatform.Windows ? 150 : 20);
            ctx.SetFont(new Font(11, "Inter", FontWeight.SemiBold));
            var width = ctx.MeasureText(fpsText).Size.Width;
            DesktopStyle.Text(ctx, fpsText, (right - width, titleY), 11, DesktopStyle.Accent, FontWeight.SemiBold);
        }
        ctx.Save(); ctx.BeginPath(); ctx.Rect((rect.X + railWidth + 16, crumbY, crumbWidth, 28)); ctx.Clip();
        if (selected is null)
            DesktopStyle.Text(ctx, "DEMOS", (rect.X + railWidth + 24, crumbY + 7.5f), 11, DesktopStyle.Muted, FontWeight.SemiBold);
        else
        {
            RenderChild(ctx, back);
            DesktopStyle.Text(ctx, ">", (back.Frame.Right + 2, crumbY + 7.5f), 11, DesktopStyle.Muted);
            var leafX = back.Frame.Right + 22;
            if (history.Count > 0)
            {
                RenderChild(ctx, parentCrumb);
                DesktopStyle.Text(ctx, ">", (parentCrumb.Frame.Right + 2, crumbY + 7.5f), 11, DesktopStyle.Muted);
                leafX = parentCrumb.Frame.Right + 22;
            }
            DesktopStyle.Text(ctx, currentCrumb, (leafX, crumbY + 7.5f), 11, DesktopStyle.Muted, FontWeight.SemiBold);
        }
        ctx.Restore();
        DesktopStyle.Text(ctx, ".NET 10  /  Native desktop", (rect.X + 22, rect.Bottom - 22), 10, DesktopStyle.Muted);
        RenderChild(ctx, sidebar);
        DesktopStyle.Surface(ctx, workspace, Colors.White, 5);
        ctx.Save(); ctx.BeginPath(); ctx.RoundRect(workspace, 5); ctx.Clip();
        var title = history.Count > 0 && active is Example detail ? detail.Title : selected?.Title ?? "Built with Xui";
        var subtitle = selected?.Description ?? "One framework. A collection of possibilities. Explore them live.";
        DesktopStyle.Text(ctx, title, (workspace.X + 20, workspace.Y + 14), 24, weight: FontWeight.SemiBold);
        DesktopStyle.Text(ctx, subtitle, (workspace.X + 20, workspace.Y + 48), 12, DesktopStyle.Muted);
        RenderChild(ctx, active);
        ctx.Restore();
    }
}

internal interface IDesktopExamplePresentation
{
    void UseDesktopPresentation();
}
