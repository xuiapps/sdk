using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.ToolKit.UI.Mobile.Navigation;
using Xui.ToolKit.UI.Widgets;

namespace Xui.ToolKit.UI.Navigation;

/// <summary>A small application shell: a home page and push navigation on mobile,
/// or a persistent sidebar with replaceable content on desktop.</summary>
public sealed class NavigationShell : ViewCollection
{
    private readonly Dictionary<string, NavigationItem> items;
    private readonly Dictionary<string, View> pages = new();
    private readonly Dictionary<string, Button> menu = new();
    private readonly View home;
    private readonly NavigationView? mobile;
    private readonly ScrollView? sidebar;
    private View current;

    /// <summary>Creates a shell with a brand view and a short list of destinations.</summary>
    /// <param name="title">Application title shown in the desktop sidebar.</param>
    /// <param name="brand">Logo or other home-page branding.</param>
    /// <param name="destinations">Unique, nonempty destination IDs; "Home" is reserved.</param>
    /// <param name="desktop">Whether to show a persistent sidebar.</param>
    public NavigationShell(string title, View brand, IEnumerable<NavigationItem> destinations, bool desktop)
    {
        items = destinations.ToDictionary(item => item.Id);
        if (items.Keys.Any(id => string.IsNullOrWhiteSpace(id) || id == "Home"))
            throw new ArgumentException("Navigation IDs must be nonempty and cannot be Home.", nameof(destinations));

        var homeContent = new VerticalStack
        {
            MaximumWidth = 320, HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Middle,
            Margin = new Frame { Top = 24, Right = 24, Bottom = 136, Left = 24 },
        };
        brand.HorizontalAlignment = HorizontalAlignment.Center;
        brand.Margin = new Frame { Top = 16, Right = 16, Bottom = 48, Left = 16 };
        homeContent.Add(brand);
        foreach (var item in items.Values)
            homeContent.Add(new Button { Id = $"Home.{item.Id}", Text = item.Title, Margin = 6,
                HorizontalAlignment = HorizontalAlignment.Stretch, Clicked = () => Navigate(item.Id) });
        home = new PageSurface(homeContent) { Id = "Home" };
        current = home;

        if (!desktop)
        {
            mobile = new NavigationView(home);
            Add(mobile);
            return;
        }

        var links = new VerticalStack { Margin = 16 };
        links.Add(new Label { Text = title, FontFamily = "Inter", FontSize = 20, Margin = 12 });
        AddLink("Home", "Home", ShowHome);
        foreach (var item in items.Values) AddLink(item.Id, item.Title, () => Navigate(item.Id));
        sidebar = new ScrollView { Id = "Sidebar", Content = links };
        Add(sidebar);
        Add(home);
        Select("Home");

        void AddLink(string id, string text, Action clicked)
        {
            var button = new Button { Id = $"Menu.{id}", Text = text, Clicked = clicked,
                Margin = 4, HorizontalAlignment = HorizontalAlignment.Stretch, LabelTextAlign = TextAlign.Left };
            menu.Add(id, button);
            links.Add(button);
        }
    }

    /// <summary>Opens a destination. Desktop pages retain their state while switching.</summary>
    public void Navigate(string id)
    {
        var item = items[id];
        if (mobile is not null)
        {
            if (!mobile.IsTransitioning)
                mobile.Push(new NavigationPage(item.Title, item.Create(), mobile.Pop));
            return;
        }
        if (!pages.TryGetValue(id, out var page))
            pages.Add(id, page = new NavigationPage(item.Title, item.Create()));
        Replace(page);
        Select(id);
    }

    private void ShowHome() { Replace(home); Select("Home"); }
    private void Replace(View page)
    {
        if (ReferenceEquals(current, page)) return;
        Remove(current);
        current = page;
        Add(current);
    }
    private void Select(string id)
    {
        foreach (var entry in menu)
        {
            entry.Value.Variant = entry.Key == id ? ButtonVariant.Filled : ButtonVariant.Text;
            entry.Value.InvalidateRender();
        }
    }

    private nfloat SidebarWidth(nfloat width) => nfloat.Min(208, width * (nfloat)0.4);
    /// <inheritdoc/>
    protected override Size MeasureCore(Size available, IMeasureContext context)
    {
        if (mobile is not null) return mobile.Measure(available, context);
        var width = SidebarWidth(available.Width);
        sidebar!.Measure((width, available.Height), context);
        current.Measure((available.Width - width, available.Height), context);
        return available;
    }
    /// <inheritdoc/>
    protected override void ArrangeCore(Rect rect, IMeasureContext context)
    {
        if (mobile is not null) { mobile.Arrange(rect, context); return; }
        var width = SidebarWidth(rect.Width);
        sidebar!.Arrange((rect.X, rect.Y, width, rect.Height), context);
        current.Arrange((rect.X + width, rect.Y, rect.Width - width, rect.Height), context);
    }
    /// <inheritdoc/>
    protected override void RenderCore(IContext context)
    {
        context.SetFill(Colors.White); context.FillRect(Frame);
        if (sidebar is not null) { context.SetFill(new Color(0xF5F2F9FF)); context.FillRect(sidebar.Frame); }
        base.RenderCore(context);
    }

    private sealed class PageSurface : ViewCollection
    {
        private readonly View child;
        public PageSurface(View content) { child = content; Add(content); }
        protected override Size MeasureCore(Size available, IMeasureContext context) { child.Measure(available, context); return available; }
        protected override void ArrangeCore(Rect rect, IMeasureContext context) => child.Arrange(rect, context);
    }
}
