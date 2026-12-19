using Xui.Apps.DemoApp.Examples;
using Xui.Apps.DemoApp.Pages.Business;
using Xui.Core.Actual;
using Xui.Core.Canvas;
using Xui.Core.Canvas.Composition.Graphics;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.ToolKit.UI.Mobile.Navigation;
using NFloat = System.Runtime.InteropServices.NFloat;

namespace Xui.Apps.DemoApp.Pages;

/// <summary>Mobile presentation shell for an individual DemoApp example.</summary>
public sealed class MobileExamplePage<T> : ViewCollection, IPage, INavigationAware
    where T : Example, new()
{
    private NFloat HeaderHeight => content is IMobileBusinessLayout ? 60 : header is MobileExampleBackButton button ? (button.Compact ? 0 : 44) : 48;
    private Size HeaderSize(NFloat width) => header is MobileExampleBackButton button ? new(button.Compact ? 44 : 84, 44) : new(width, HeaderHeight);
    private readonly T content;
    private readonly View header;
    private readonly MobileExampleFooter? footer;
    private readonly MobileExampleSectionMenu? sectionMenu;

    public MobileExamplePage() : this(new T()) { }

    public MobileExamplePage(T content)
    {
        this.content = content;
        if (content is IMobileExamplePresentation mobilePresentation)
            mobilePresentation.UseMobilePresentation();
        header = content switch
        {
            IMobileBusinessLayout layout => layout.CreateHeader(),
            IBusinessExample app => new MobileExampleBackButton { Business = app },
            IMobileExamplePresentation { OverlayBackButton: true } => new MobileExampleBackButton { Compact = true },
            _ => new MobileExampleHeader(content.Title)
        };
        Add(content);
        Add(header);
        if (content is IExampleSectionNavigator { ShowsMobileSectionControls: true } sections)
        {
            sectionMenu = new MobileExampleSectionMenu(sections);
            footer = new MobileExampleFooter(sections, () => sectionMenu.IsOpen = !sectionMenu.IsOpen);
            Add(footer);
            Add(sectionMenu);
        }
    }

    /// <inheritdoc/>
    public PagePresentation Presentation => new();

    public void OnNavigationStateChanged(in NavigationStateChange change)
    {
        if (content is INavigationAware aware)
            aware.OnNavigationStateChanged(in change);
    }

    private NFloat BottomInset => content is IMobileBusinessLayout &&
        GetService(typeof(ISafeAreaInsets)) is ISafeAreaInsets device ? device.Insets.Bottom : 0;

    protected override Size MeasureCore(Size available, IMeasureContext context)
    {
        if (content is IMobileBusinessLayout layout) layout.SetBottomInset(BottomInset);
        header.Measure(HeaderSize(available.Width), context);
        var footerHeight = footer is null ? 0 : footer.Measure((available.Width - 32, 48), context).Height + 16;
        sectionMenu?.Measure(available, context);
        var reserved = HeaderHeight + footerHeight - BottomInset;
        return content.Measure(available - (0, reserved), context) + new Size(0, reserved);
    }

    protected override void ArrangeCore(Rect rect, IMeasureContext context)
    {
        var contentRect = rect;
        if (content is IMobileExamplePresentation { OverlayBackButton: true } overlay &&
            GetService(typeof(ISafeAreaInsets)) is ISafeAreaInsets device)
        {
            var insets = device.Insets;
            // Navigation already positioned the header inside the safe area.
            // Expand only the game surface so its background reaches every edge.
            contentRect += insets;
            overlay.SetControlInsets(insets);
        }
        header.Arrange(new Rect(rect.TopLeft, HeaderSize(rect.Width)), context);
        var footerHeight = footer is null ? 0 : 64;
        content.Arrange((contentRect.X, contentRect.Y + HeaderHeight, contentRect.Width, contentRect.Height + BottomInset - HeaderHeight - footerHeight), context);
        footer?.Arrange((rect.X + 16, rect.Bottom - 56, rect.Width - 32, 48), context);
        sectionMenu?.Arrange(rect, context);
    }

    private void RenderSurface(IContext context, View view)
    {
        var bounds = new Rect(view.Frame.X - 24, view.Frame.Y - 24, view.Frame.Width + 48, view.Frame.Height + 48);
        if (ReferenceEquals(view, content) && content is IMobileExamplePresentation { DrawsUnderHeader: true }
            && this.TryFindParent<RootView>(out var windowRoot))
            bounds = windowRoot.Window.DisplayArea;
        using var group = context.Group(new GroupOptions
        {
            Key = view, ViewBacking = true, Bounds = bounds,
            HasUpdates = view.RequiresRender(context)
        });
        if (group.NeedsRedraw) RenderChild(context, view,
            this.TryFindParent<RootView>(out var root) ? root.Window.DisplayArea : Frame);
    }

    protected override void RenderCore(IContext context)
    {
        if (content is IBusinessExample { Surface: { } surface })
        {
            context.SetFill(surface);
            var bounds = GetService(typeof(ISafeAreaInsets)) is ISafeAreaInsets device
                ? Frame + device.Insets : Frame;
            context.FillRect(bounds);
            if (bounds.Bottom > Frame.Bottom && content is IBusinessExample { BottomSurface: { } bottom })
            {
                context.SetFill(bottom);
                context.FillRect((Frame.X, Frame.Bottom, Frame.Width, bounds.Bottom - Frame.Bottom));
            }
        }
        RenderSurface(context, content);
        if (sectionMenu is not null)
            RenderSurface(context, sectionMenu);
        if (footer is not null)
            RenderSurface(context, footer);
        if (header is MobileExampleBackButton || content is IMobileBusinessLayout) RenderSurface(context, header);
        else RenderChild(context, header);
    }
}
