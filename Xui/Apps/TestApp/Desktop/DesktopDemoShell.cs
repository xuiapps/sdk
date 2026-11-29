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
    public const int TitleHeight = 48;
    private readonly VerticalStack links = new();
    private readonly ScrollView sidebar;
    private readonly DesktopNavButton overview;
    private readonly DesktopNavButton settingsButton;
    private readonly DesktopSettingsExample settingsPage = new();
    private readonly DesktopGalleryHeader header;
    private readonly DesktopFrameRate? frameRate;
    private readonly DesktopDemoOptions options;
    private readonly Dictionary<string, DesktopNavButton> buttons = new();
    private readonly Dictionary<string, Example> pages = new();
    private readonly Stack<Example> history = new();
    private readonly DesktopOverview home;
    private View active;
    private DesktopDemo? selected;
    private NFloat railWidth;
    private Rect workspace;
    private ExampleSettings? settings;
    private bool showDeveloperFeatures;
    public string SelectedDemoId => ReferenceEquals(active, settingsPage) ? "Settings" : selected?.Id ?? "Overview";
    internal NFloat DemoAreaLeft => workspace.X;
    internal NFloat ContentBottomInset { get; set; }
    private DesktopGallery.Introduction? pageIntroduction;
    private NFloat pageHeaderHeight;

    public DesktopDemoShell(DesktopFrameRate? frameRate = null, DesktopDemoOptions? options = null)
    {
        this.frameRate = frameRate;
        this.options = options ?? new DesktopDemoOptions();
        Id = "DesktopDemoShell";
        overview = new DesktopNavButton { Id = "Overview", Text = "Overview", Icon = MobileDemoIcon.Grid, IsSelected = true, Clicked = ShowOverview };
        settingsButton = new DesktopNavButton
        {
            Id = "Settings", Text = "Settings", Icon = MobileDemoIcon.Settings, IsMuted = true,
            Margin = (24, 0, 16, 0), Clicked = ShowSettings,
        };
        links.Add(overview);
        Add(sidebar = new ScrollView { Id = "DesktopSidebar", Content = links });
        // Leave 8 px between each row's state surface and the scrollbar's inner edge.
        links.Margin = (0, sidebar.ScrollbarWidth + 2 + 8, 0, 0);
        Add(header = new DesktopGalleryHeader(ShowOverview, PopExample));
        if (frameRate is not null) header.SetFrameRate("— FPS");
        Add(active = home = new DesktopOverview(SelectDemo, ShowSettings));
        UpdatePageIntroduction();
    }

    protected override void OnActivate()
    {
        base.OnActivate();
        settings = GetService(typeof(ExampleSettings)) as ExampleSettings;
        if (settings is not null) settings.Changed += OnSettingsChanged;
        RebuildMenu();
    }

    protected override void OnDeactivate()
    {
        if (settings is not null) settings.Changed -= OnSettingsChanged;
        settings = null;
        base.OnDeactivate();
    }

    private void OnSettingsChanged()
    {
        if (showDeveloperFeatures == (settings?.ShowDeveloperFeatures ?? false)) return;
        RebuildMenu();
        if (!showDeveloperFeatures && selected?.Group == DesktopDemoCatalog.DeveloperGroup) ShowOverview();
    }

    private void RebuildMenu()
    {
        showDeveloperFeatures = settings?.ShowDeveloperFeatures ?? false;
        links.Clear();
        buttons.Clear();
        links.Add(overview);
        string? group = null;
        var platform = (GetService(typeof(IDeviceInfo)) as IDeviceInfo)?.Platform;
        var visibleDemos = DesktopDemoCatalog.Visible(platform, showDeveloperFeatures, options).ToArray();
        home.UpdateDemos(visibleDemos);
        foreach (var demo in visibleDemos)
        {
            if (group != demo.Group)
            {
                group = demo.Group;
                links.Add(new Label { Text = group, FontFamily = "Inter", FontSize = 10,
                    FontWeight = FontWeight.Medium, TextColor = DesktopStyle.Muted, Margin = (14, 10, 6, 10) });
            }
            var button = new DesktopNavButton { Id = demo.Id, Text = demo.Title, Icon = demo.Icon,
                Clicked = () => SelectDemo(demo.Id), Margin = (1, 0), IsSelected = selected?.Id == demo.Id };
            buttons.Add(demo.Id, button);
            links.Add(button);
        }
        links.Add(settingsButton);
        Invalidate();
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

    private void ShowSettings()
    {
        selected = null;
        history.Clear();
        Show(settingsPage);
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
        Add(active);
        UpdatePageIntroduction();
        Notify(active, NavigationPhase.Appeared, NavigationRole.Incoming);
        overview.IsSelected = ReferenceEquals(active, home);
        settingsButton.IsSelected = ReferenceEquals(active, settingsPage);
        foreach (var (id, button) in buttons) button.IsSelected = id == selected?.Id;
        header.SetBreadcrumb(settingsButton.IsSelected ? "Settings" : selected?.Title,
            history.Count > 0 && active is Example detail ? detail.Title : null);
        Invalidate();
    }

    private void UpdatePageIntroduction()
    {
        if (pageIntroduction is not null) Remove(pageIntroduction);
        pageIntroduction = null;
        pageHeaderHeight = 0;
        if (active is IDesktopFullPage) return;

        var title = history.Count > 0 && active is Example detail ? detail.Title : selected?.Title ?? "Built with Xui";
        var description = active is Pages.Market.MarketDetailExample stock
            ? stock.Stock.Name + " · Price history and trading activity."
            : selected?.Description ?? "One framework. A collection of possibilities. Explore them live.";
        pageIntroduction = new DesktopGallery.Introduction(selected?.Group ?? "THE GALLERY", title, description)
        {
            Id = "DesktopPageIntroduction", Margin = (28, 28, 32, 28)
        };
        Add(pageIntroduction);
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
            header.SetFrameRate(frameRate.FramesPerSecond is { } fps ? $"{fps} FPS" : "— FPS");
        }
    }

    public bool IsTitleBarControl(Point point) => header.IsControl(point);

    protected override Size MeasureCore(Size available, IMeasureContext context)
    {
        railWidth = available.Width < 760 ? 184 : 224;
        sidebar.Measure((railWidth - 10, NFloat.Max(0, available.Height - TitleHeight - 12)), context);
        var platform = (GetService(typeof(IDeviceInfo)) as IDeviceInfo)?.Platform;
        header.Configure(available.Width < 600, (platform == DevicePlatform.Windows ? 150 : 20) - DesktopStyle.WindowRightInset);
        header.Measure((NFloat.Max(1, available.Width - railWidth - 3 - DesktopStyle.WindowRightInset), TitleHeight), context);
        var width = NFloat.Max(1, available.Width - railWidth - 3 - DesktopStyle.WindowRightInset);
        var height = NFloat.Max(1, available.Height - ContentBottomInset - TitleHeight - 8);
        pageHeaderHeight = pageIntroduction?.Measure((width, NFloat.PositiveInfinity), context).Height ?? 0;
        var inset = pageIntroduction is null ? (NFloat)0 : 28;
        active.Measure((NFloat.Max(1, width - inset * 2), NFloat.Max(1, height - pageHeaderHeight - inset)), context);
        return available;
    }

    protected override void ArrangeCore(Rect rect, IMeasureContext context)
    {
        sidebar.Arrange((rect.X + 10, rect.Y + TitleHeight + 12, railWidth - 10, NFloat.Max(0, rect.Height - TitleHeight - 12)), context);
        workspace = new(rect.X + railWidth + 3, rect.Y + TitleHeight + 5,
            NFloat.Max(1, rect.Width - railWidth - 3 - DesktopStyle.WindowRightInset), NFloat.Max(1, rect.Height - ContentBottomInset - TitleHeight - 8));
        header.Arrange((workspace.X, rect.Y, workspace.Width, TitleHeight), context);
        pageIntroduction?.Arrange((workspace.X, workspace.Y, workspace.Width, pageHeaderHeight), context);
        var inset = pageIntroduction is null ? (NFloat)0 : 28;
        active.Arrange((workspace.X + inset, workspace.Y + pageHeaderHeight, NFloat.Max(1, workspace.Width - inset * 2),
            NFloat.Max(1, workspace.Height - pageHeaderHeight - inset)), context);
    }

    protected override void RenderCore(IContext ctx)
    {
        var rect = Frame;
        var platform = (GetService(typeof(IDeviceInfo)) as IDeviceInfo)?.Platform;
        NFloat logoX = rect.X + (platform == DevicePlatform.MacOS ? 88 : 20);
        ctx.Save(); ctx.Translate((logoX, rect.Y + 13)); ctx.Scale((0.375f, 0.375f)); XuiLogo.Instance.Render(ctx); ctx.Restore();
        DesktopStyle.Text(ctx, "Xui", (logoX + 33, rect.Y + 15), 16, weight: FontWeight.SemiBold);
        RenderChild(ctx, header);
        RenderChild(ctx, sidebar);
        DesktopStyle.Surface(ctx, workspace, Colors.White, 8);
        ctx.Save(); ctx.BeginPath(); ctx.RoundRect(workspace, 8); ctx.Clip();
        if (pageIntroduction is not null) RenderChild(ctx, pageIntroduction);
        RenderChild(ctx, active);
        ctx.Restore();
    }
}

internal interface IDesktopExamplePresentation
{
    void UseDesktopPresentation();
}

/// <summary>A desktop page that owns its introduction and uses the whole demo panel.</summary>
internal interface IDesktopFullPage { }
