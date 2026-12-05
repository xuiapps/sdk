using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using NFloat = System.Runtime.InteropServices.NFloat;
using static Xui.Apps.DemoApp.Desktop.DesktopGallery;

namespace Xui.Apps.DemoApp.Desktop;

/// <summary>Centers a heading and its demo as one document, scrolling on short windows.</summary>
internal sealed class DesktopCenteredContent : ViewCollection
{
    private readonly CenteredDocument document;
    private readonly ScrollView scroll;

    public DesktopCenteredContent(string category, string title, string description, View content, string scrollId,
        NFloat maximumWidth, NFloat headingInset = default)
    {
        var heading = new Introduction(category, title, description) { Margin = (0, headingInset, 32, headingInset) };
        document = new CenteredDocument(new VerticalStack { Content = [heading, content] }, maximumWidth);
        Add(scroll = new ScrollView { Id = scrollId, Content = document });
    }

    protected override Size MeasureCore(Size available, IMeasureContext context)
    {
        document.MinimumHeight = available.Height;
        scroll.Measure(available, context);
        return available;
    }

    protected override void ArrangeCore(Rect rect, IMeasureContext context) => scroll.Arrange(rect, context);

    private sealed class CenteredDocument : ViewCollection
    {
        private readonly View content;
        private readonly NFloat maximumWidth;
        private NFloat contentHeight;

        public CenteredDocument(View content, NFloat maximumWidth)
        {
            this.content = content;
            this.maximumWidth = maximumWidth;
            Add(content);
        }

        private NFloat WidthFor(NFloat available) => NFloat.Max(1, NFloat.Min(maximumWidth, available - 56));

        protected override Size MeasureCore(Size available, IMeasureContext context)
        {
            contentHeight = content.Measure((WidthFor(available.Width), NFloat.PositiveInfinity), context).Height;
            return (available.Width, contentHeight + 56);
        }

        protected override void ArrangeCore(Rect rect, IMeasureContext context)
        {
            var width = WidthFor(rect.Width);
            content.Arrange((rect.Center.X - width / 2, rect.Center.Y - contentHeight / 2, width, contentHeight), context);
        }
    }
}
