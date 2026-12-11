using Xui.Apps.DemoApp.Pages;
using Xui.Core.Abstract.Events;
using Xui.Core.Canvas;
using Xui.Core.DI;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Core.UI.Input;
using Xui.ToolKit.UI.Mobile.Navigation;
using Xui.ToolKit.UI.Widgets;
using NFloat = System.Runtime.InteropServices.NFloat;

namespace Xui.Apps.DemoApp.Desktop;

/// <summary>Desktop navigation keeps demos alive while detaching inactive view trees.</summary>
public sealed class DesktopDemoShell : ViewCollection, IExampleNavigation
{
    public const int TitleHeight = 48;
    // Keep in sync with the homepage's minimum desktop iframe width.
    public const int CompactWidth = 600;
    private const int CompactRailWidth = 64;
    private const int ExpandedRailWidth = 224;
    private NFloat menuExpansion, menuFrom, menuTarget;
    private TimeSpan? menuStarted;
    private bool menuAnimating, navigatingFromMenu;
    private bool MenuVisible => IsCompactNavigation && (IsNavigationOpen || menuExpansion > 0);
    private NFloat MenuWidth => IsCompactNavigation
        ? CompactRailWidth + (ExpandedRailWidth - CompactRailWidth) * menuExpansion : ExpandedRailWidth;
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
    private readonly List<MenuSection> sections = new();
    private readonly NavigationCover backdrop;
    public bool IsCompactNavigation { get; private set; }
    public bool IsNavigationOpen { get; private set; }
    // Keep the page attached and painted behind the menu, but expose only the
    // modal navigation to hit testing and Tab traversal while it is open.
    public override int Count => MenuVisible ? 2 : base.Count;
    public override View this[int index] => MenuVisible
        ? index switch { 0 => backdrop, 1 => sidebar, _ => throw new IndexOutOfRangeException() }
        : base[index];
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
        overview = new DesktopNavButton { Id = "Overview", Text = "Overview", Icon = MobileDemoIcon.Grid, IsSelected = true,
            Clicked = () => NavigateFromMenu(ShowOverview), DismissNavigation = CloseNavigation };
        settingsButton = new DesktopNavButton
        {
            Id = "Settings", Text = "Settings", Icon = MobileDemoIcon.Settings, IsMuted = true,
            Margin = (24, 0, 16, 0), Clicked = () => NavigateFromMenu(ShowSettings), DismissNavigation = CloseNavigation,
        };
        links.Add(overview);
        Add(sidebar = new ScrollView { Id = "DesktopSidebar", Content = links });
        // Leave 8 px between each row's state surface and the scrollbar's inner edge.
        links.Margin = (0, sidebar.ScrollbarWidth + 2 + 8, 0, 0);
        Add(header = new DesktopGalleryHeader(ShowOverview, PopExample));
        if (frameRate is not null) header.SetFrameRate("— FPS");
        Add(active = home = new DesktopOverview(SelectDemo, ShowSettings));
        Add(backdrop = new NavigationCover(CloseNavigation, new Color(0x00000055)) { Id = "DesktopMenuBackdrop" });
        UpdatePageIntroduction();
        OrderNavigation();
    }

    protected override void OnActivate()
    {
        base.OnActivate();
        settings = GetService(typeof(ExampleSettings)) as ExampleSettings;
        if (settings is not null) settings.Changed += OnSettingsChanged;
        RebuildMenu();
#if MACOS
        if (Environment.GetCommandLineArgs().Contains("--gpu-spreadsheet"))
            SelectDemo("GpuGrid");
#endif
    }

    protected override void OnDeactivate()
    {
        IsNavigationOpen = false; // Deactivate the entire retained tree, including the page.
        menuExpansion = 0;
        menuAnimating = false;
        if (settings is not null) settings.Changed -= OnSettingsChanged;
        settings = null;
        base.OnDeactivate();
    }

    private void OnSettingsChanged()
    {
        if (showDeveloperFeatures == (settings?.ShowDeveloperFeatures ?? false)) return;
        RebuildMenu();
        if (!showDeveloperFeatures && DesktopDemoCatalog.IsDeveloperGroup(selected?.Group)) ShowOverview();
    }

    private void RebuildMenu()
    {
        showDeveloperFeatures = settings?.ShowDeveloperFeatures ?? false;
        links.Clear();
        buttons.Clear();
        sections.Clear();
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
                var section = new MenuSection { Text = group, FontFamily = "Inter", FontSize = 10,
                    FontWeight = FontWeight.Medium, TextColor = DesktopStyle.Muted };
                sections.Add(section);
                links.Add(section);
            }
            var button = new DesktopNavButton { Id = demo.Id, Text = demo.Title, Icon = demo.Icon,
                Clicked = () => NavigateFromMenu(() => SelectDemo(demo.Id)), DismissNavigation = CloseNavigation,
                Margin = (1, 0), IsSelected = selected?.Id == demo.Id };
            buttons.Add(demo.Id, button);
            links.Add(button);
        }
        links.Add(settingsButton);
        UpdateNavigationAppearance();
        Invalidate();
    }

    public void SelectDemo(string id)
    {
        var demo = DesktopDemoCatalog.All.FirstOrDefault(d => d.Id == id);
        if (demo is null || !buttons.ContainsKey(id)) return;
        if (!navigatingFromMenu) CloseNavigation();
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
        if (!navigatingFromMenu) CloseNavigation();
        if (ReferenceEquals(active, page)) return;
        Notify(active, NavigationPhase.Disappeared, NavigationRole.Outgoing);
        Remove(active);
        active = page;
        Add(active);
        UpdatePageIntroduction();
        OrderNavigation();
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

    public bool IsTitleBarControl(Point point) => IsNavigationOpen || header.IsControl(point);

    private void NavigateFromMenu(Action navigate)
    {
        // A tap on an icon both opens its labels and selects the destination.
        // Mouse clicks also leave the fly-out open until the pointer leaves it.
        if (IsCompactNavigation) OpenNavigation();
        navigatingFromMenu = true;
        try { navigate(); }
        finally { navigatingFromMenu = false; }
        if (IsNavigationOpen) (buttons.GetValueOrDefault(SelectedDemoId) ?? overview).Focus();
    }

    private void OpenNavigation()
    {
        if (!IsCompactNavigation || IsNavigationOpen) return;
        IsNavigationOpen = true;
        AnimateNavigation(1);
        (buttons.GetValueOrDefault(SelectedDemoId) ?? overview).Focus();
    }

    private void CloseNavigation()
    {
        if (!IsNavigationOpen) return;
        IsNavigationOpen = false;
        AnimateNavigation(0);
        (buttons.GetValueOrDefault(SelectedDemoId) ?? overview).Focus();
    }

    public override void OnPointerEvent(ref PointerEventRef e, EventPhase phase)
    {
        base.OnPointerEvent(ref e, phase);
        if (!IsCompactNavigation || phase != EventPhase.Tunnel || e.State.PointerType != PointerType.Mouse) return;
        if (e.Type is PointerEventType.Move or PointerEventType.Enter)
        {
            var point = e.State.Position;
            if (point.X < Frame.X + CompactRailWidth && point.Y >= Frame.Y + TitleHeight && Frame.Contains(point))
                OpenNavigation();
            else if (IsNavigationOpen && (point.X >= Frame.X + ExpandedRailWidth || !Frame.Contains(point)))
                CloseNavigation();
        }
        else if (e.Type == PointerEventType.Leave && !Frame.Contains(e.State.Position)) CloseNavigation();
    }

    private void AnimateNavigation(NFloat target)
    {
        menuFrom = menuExpansion;
        menuTarget = target;
        menuStarted = null;
        menuAnimating = menuExpansion != target;
        if (GetService(typeof(IDeviceInfo)) is IDeviceInfo { PrefersReducedMotion: true })
        {
            menuExpansion = target;
            menuAnimating = false;
        }
        UpdateNavigationAppearance();
        Invalidate();
        if (menuAnimating) RequestAnimationFrame();
    }

    protected override void AnimateCore(TimeSpan previous, TimeSpan current)
    {
        // Count/indexer expose only modal input targets while the fly-out is open.
        // The retained page must still receive frames to finish loading and animate.
        foreach (var child in children) child.Animate(previous, current);
        if (!menuAnimating) return;
        menuStarted ??= current;
        var t = NFloat.Clamp((NFloat)(current - menuStarted.Value).TotalMilliseconds / 240, 0, 1);
        var eased = 1 - (1 - t) * (1 - t) * (1 - t);
        menuExpansion = menuFrom + (menuTarget - menuFrom) * eased;
        menuAnimating = t < 1;
        UpdateNavigationAppearance();
        Invalidate();
        if (menuAnimating) RequestAnimationFrame();
    }

    private void UpdateNavigationAppearance()
    {
        // The narrow fly-out only reveals text and width. Header space, icon
        // positions, row heights and scroll offset never change.
        overview.IsCompact = settingsButton.IsCompact = IsCompactNavigation;
        overview.LabelOpacity = settingsButton.LabelOpacity = IsCompactNavigation ? menuExpansion : 1;
        foreach (var button in buttons.Values)
        {
            button.IsCompact = IsCompactNavigation;
            button.LabelOpacity = IsCompactNavigation ? menuExpansion : 1;
        }
        foreach (var section in sections) section.Opacity = IsCompactNavigation ? menuExpansion : 1;
        settingsButton.Margin = IsCompactNavigation ? (1, 0) : (24, 0, 16, 0);
        backdrop.Opacity = menuExpansion;
        backdrop.SetActive(MenuVisible);
    }

    private void OrderNavigation()
    {
        // Match hit-test order to painting without detaching the retained controls.
        children.Remove(backdrop); children.Add(backdrop);
        children.Remove(sidebar); children.Add(sidebar);
    }

    protected override Size MeasureCore(Size available, IMeasureContext context)
    {
        var compact = available.Width <= CompactWidth;
        if (compact != IsCompactNavigation)
        {
            IsCompactNavigation = compact;
            IsNavigationOpen = false;
            menuExpansion = menuTarget = 0;
            menuAnimating = false;
            UpdateNavigationAppearance();
        }
        railWidth = compact ? CompactRailWidth : ExpandedRailWidth;
        var menuWidth = MenuWidth;
        sidebar.Measure((menuWidth - 10, NFloat.Max(0, available.Height - TitleHeight - 12)), context);
        backdrop.Measure(available, context);
        var platform = (GetService(typeof(IDeviceInfo)) as IDeviceInfo)?.Platform;
        header.Configure(compact, (platform == DevicePlatform.Windows ? 150 : 20) - DesktopStyle.WindowRightInset);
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
        sidebar.Arrange((rect.X + 10, rect.Y + TitleHeight + 12, MenuWidth - 10,
            NFloat.Max(0, rect.Height - TitleHeight - 12)), context);
        backdrop.Arrange((rect.X + railWidth, rect.Y, NFloat.Max(1, rect.Width - railWidth), rect.Height), context);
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
        RenderChild(ctx, header);
        if (active is Pages.GpuGrid.GpuGridExample)
        {
            // The grid owns the whole workspace. A canvas path clip can force GPU surfaces to fall back.
            RenderChild(ctx, active);
        }
        else
        {
            DesktopStyle.Surface(ctx, workspace, Colors.White, 8);
            ctx.Save(); ctx.BeginPath(); ctx.RoundRect(workspace, 8); ctx.Clip();
            if (pageIntroduction is not null) RenderChild(ctx, pageIntroduction);
            RenderChild(ctx, active);
            ctx.Restore();
        }
        RenderChild(ctx, backdrop);
        if (IsCompactNavigation)
        {
            ctx.SetFill(DesktopStyle.Canvas);
            ctx.FillRect((rect.X, rect.Y, MenuWidth, rect.Height));
        }
        RenderChild(ctx, sidebar);
        NFloat logoX = rect.X + (platform == DevicePlatform.MacOS ? 88 : 20);
        if (!IsCompactNavigation || platform != DevicePlatform.MacOS)
        {
            ctx.Save(); ctx.Translate((logoX, rect.Y + 13)); ctx.Scale((0.375f, 0.375f)); XuiLogo.Instance.Render(ctx); ctx.Restore();
            if (!IsCompactNavigation || menuExpansion > 0)
            {
                ctx.Save(); ctx.GlobalAlpha = IsCompactNavigation ? menuExpansion : 1;
                DesktopStyle.Text(ctx, "Xui", (logoX + 33, rect.Y + 15), 16, weight: FontWeight.SemiBold);
                ctx.Restore();
            }
        }
    }

    private sealed class MenuSection : Label
    {
        private NFloat opacity = 1;
        public MenuSection() => Margin = (14, 10, 6, 10);
        public NFloat Opacity
        {
            get => opacity;
            set { if (opacity == value) return; opacity = value; InvalidateRender(); }
        }
        protected override Size MeasureCore(Size available, IMeasureContext context)
        {
            var size = base.MeasureCore(available, context);
            // Reserve the same line height even when hidden, without letting
            // a long heading widen the collapsed rail's scrolling content.
            return (NFloat.Min(size.Width, available.Width), size.Height);
        }
        protected override void RenderCore(IContext context)
        {
            if (opacity <= 0) return;
            context.Save();
            context.BeginPath(); context.Rect(Frame); context.Clip();
            context.GlobalAlpha = opacity;
            base.RenderCore(context);
            context.Restore();
        }
        public override bool HitTest(Point point) => opacity > 0 && base.HitTest(point);
    }

    private sealed class NavigationCover(Action clicked, Color? color = null) : Button
    {
        private bool active;
        private NFloat opacity;
        public NFloat Opacity
        {
            get => opacity;
            set { if (opacity == value) return; opacity = value; InvalidateRender(); }
        }
        public void SetActive(bool value)
        {
            if (active == value) return;
            active = value;
            Clicked = clicked;
            InvalidateHitTest();
            InvalidateRender();
        }
        public override bool Focusable => active;
        public override bool HitTest(Point point) => active && base.HitTest(point);
        protected override Size MeasureCore(Size available, IMeasureContext context) => available;
        protected override void RenderCore(IContext context)
        {
            if (active && color is { } fill)
            {
                context.Save(); context.GlobalAlpha = Opacity;
                context.SetFill(fill); context.FillRect(Frame); context.Restore();
            }
        }
        public override void OnScrollWheel(ref ScrollWheelEventRef e)
        {
            e.Handled = true;
        }
        public override void OnZoom(ref ZoomEventRef e) => e.Handled = true;
        public override void OnKeyDown(ref KeyEventRef e)
        {
            if (e.Key is VirtualKey.Return or VirtualKey.Space || (e.Key == VirtualKey.Escape && color is not null))
            {
                if (!e.IsRepeat) clicked();
                e.Handled = true;
            }
            else base.OnKeyDown(ref e);
        }
    }
}

internal interface IDesktopExamplePresentation
{
    void UseDesktopPresentation();
}

/// <summary>A desktop page that owns its introduction and uses the whole demo panel.</summary>
internal interface IDesktopFullPage { }
