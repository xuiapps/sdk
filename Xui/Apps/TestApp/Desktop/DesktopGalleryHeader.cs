using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Core.UI.Layout;
using NFloat = System.Runtime.InteropServices.NFloat;

namespace Xui.Apps.TestApp.Desktop;

/// <summary>One responsive grid and one alphabetic baseline for the gallery chrome.</summary>
internal sealed class DesktopGalleryHeader : Grid
{
    private readonly Breadcrumbs breadcrumbs;
    private readonly HeaderText title = new("THE INTERACTIVE GALLERY", TextAlign.Center, DesktopStyle.Muted, 10);
    private readonly HeaderText fps = new("", TextAlign.Right, DesktopStyle.Accent, 11);
    private bool? compact;
    private NFloat rightInset;

    public DesktopGalleryHeader(Action showOverview, Action popExample)
    {
        Id = "DesktopGalleryHeader";
        breadcrumbs = new Breadcrumbs(showOverview, popExample);
        Add(breadcrumbs);
        Add(title);
        Add(fps);
    }

    public void Configure(bool isCompact, NFloat fpsRightInset)
    {
        if (compact == isCompact && rightInset == fpsRightInset) return;
        compact = isCompact;
        rightInset = fpsRightInset;
        TemplateColumns = isCompact
            ? [TrackSize.Fr(1), TrackSize.Px(80 + fpsRightInset)]
            : [TrackSize.Fr(1), TrackSize.Px(200), TrackSize.Fr(1)];
        TemplateRows = isCompact ? [TrackSize.Px(20), TrackSize.Px(28)] : [TrackSize.Px(DesktopDemoShell.TitleHeight)];
        title[ColumnStart] = isCompact ? 1 : 2;
        title[ColumnSpan] = isCompact ? 2 : 1;
        title[RowStart] = 1;
        breadcrumbs[ColumnStart] = 1;
        breadcrumbs[RowStart] = isCompact ? 2 : 1;
        fps[ColumnStart] = isCompact ? 2 : 3;
        fps[RowStart] = isCompact ? 2 : 1;
        fps.Margin = (0, fpsRightInset, 0, 0);
        Invalidate();
    }

    public void SetBreadcrumb(string? selectedTitle, string? detailTitle) => breadcrumbs.SetPath(selectedTitle, detailTitle);
    public void SetFrameRate(string text) => fps.SetText(text);
    public bool IsControl(Point point) => breadcrumbs.IsControl(point);

    internal static void DrawText(IContext context, string text, Rect row, NFloat x,
        TextAlign alignment, Color color, NFloat size = default)
    {
        context.SetFont(new Font(size == 0 ? 11 : size, "Inter", FontWeight.SemiBold));
        context.TextBaseline = TextBaseline.Alphabetic;
        context.TextAlign = alignment;
        context.SetFill(color);
        context.FillText(text, new Point(x, row.Center.Y + 4));
    }

    private sealed class HeaderText(string text, TextAlign alignment, Color color, NFloat size) : View
    {
        public void SetText(string value)
        {
            if (text == value) return;
            text = value;
            InvalidateRender();
        }

        protected override Size MeasureCore(Size available, IMeasureContext context) => Size.Empty;
        protected override void RenderCore(IContext context) => DrawText(context, text, Frame,
            alignment == TextAlign.Center ? Frame.Center.X : Frame.Right, alignment, color, size);
    }

    private sealed class Breadcrumbs : ViewCollection
    {
        private readonly DesktopBreadcrumbLink back;
        private readonly DesktopBreadcrumbLink parent;
        private string leaf = "";
        private Size backSize, parentSize;

        public Breadcrumbs(Action showOverview, Action popExample)
        {
            Id = "DesktopBreadcrumbs";
            back = new DesktopBreadcrumbLink { Id = "Back", Text = "DEMOS", Clicked = showOverview };
            parent = new DesktopBreadcrumbLink { Id = "Breadcrumb.Parent", Clicked = popExample };
        }

        public void SetPath(string? selectedTitle, string? detailTitle)
        {
            if (selectedTitle is null && back.Parent is not null) Remove(back);
            else if (selectedTitle is not null && back.Parent is null) Add(back);
            if (detailTitle is null && parent.Parent is not null) Remove(parent);
            else if (detailTitle is not null && parent.Parent is null) Add(parent);
            parent.Text = selectedTitle?.ToUpperInvariant() ?? "";
            leaf = (detailTitle ?? selectedTitle ?? "").ToUpperInvariant();
            Invalidate();
        }

        public bool IsControl(Point point) => Frame.Contains(point) &&
            (back.Parent is not null && back.Frame.Contains(point) || parent.Parent is not null && parent.Frame.Contains(point));

        protected override Size MeasureCore(Size available, IMeasureContext context)
        {
            backSize = back.Measure(available, context);
            parentSize = parent.Measure(available, context);
            return Size.Empty;
        }

        protected override void ArrangeCore(Rect rect, IMeasureContext context)
        {
            var baseline = rect.Center.Y + 4;
            back.Arrange((rect.X, baseline - back.TextAscent - DesktopBreadcrumbLink.TextPadding,
                backSize.Width, backSize.Height), context);
            parent.Arrange((back.Frame.Right + 16, baseline - parent.TextAscent - DesktopBreadcrumbLink.TextPadding,
                NFloat.Min(parentSize.Width, NFloat.Max(0, rect.Width - backSize.Width - 16)), parentSize.Height), context);
        }

        protected override void RenderCore(IContext context)
        {
            context.Save();
            context.BeginPath(); context.Rect(Frame); context.Clip();
            if (back.Parent is null)
                DrawText(context, "DEMOS", Frame, Frame.X + DesktopBreadcrumbLink.TextPadding, TextAlign.Left, DesktopStyle.Muted);
            else
            {
                RenderChild(context, back);
                DrawText(context, ">", Frame, back.Frame.Right + 2, TextAlign.Left, DesktopStyle.Muted);
                var leafX = back.Frame.Right + 18;
                if (parent.Parent is not null)
                {
                    RenderChild(context, parent);
                    DrawText(context, ">", Frame, parent.Frame.Right + 2, TextAlign.Left, DesktopStyle.Muted);
                    leafX = parent.Frame.Right + 18;
                }
                DrawText(context, leaf, Frame, leafX, TextAlign.Left, DesktopStyle.Muted);
            }
            context.Restore();
        }
    }
}
