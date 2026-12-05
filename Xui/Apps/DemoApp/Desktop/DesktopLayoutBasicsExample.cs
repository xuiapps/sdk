using Xui.Apps.DemoApp.Pages.Layout;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using NFloat = System.Runtime.InteropServices.NFloat;
using static Xui.Apps.DemoApp.Desktop.DesktopGallery;

namespace Xui.Apps.DemoApp.Desktop;

internal sealed class DesktopLayoutBasicsExample : Example, IDesktopFullPage
{
    public DesktopLayoutBasicsExample()
    {
        Title = "Layout basics";
        var document = new VerticalStack { Margin = (28, 28, 40, 28) };
        document.Add(new Introduction("STACKS, SPACING & ALIGNMENT", Title,
            "Compose a page with a few simple layout properties.",
            "Explore text hierarchy, rows inside columns, and alignment within a shared space."));
        document.Add(new CardGrid(
            Card(0, "Text", "Text layout", "A vertical stack gives text its rhythm. Margins separate ideas; alignment places the caption and footer.",
                "caption.HorizontalAlignment = HorizontalAlignment.Right;\nfooter.HorizontalAlignment = HorizontalAlignment.Center;"),
            Card(1, "Stacks", "Nested stacks", "Each activity is a horizontal row with a vertical stack of text. The outer stack arranges the day from top to bottom.",
                "var row = new HorizontalStack();\nrow.Add(badge);\nrow.Add(new VerticalStack { Content = [title, detail] });"),
            Card(2, "Alignment", "Left, center & right", "Combine horizontal and vertical alignment to place nine labels in one container. Each child chooses its own anchor.",
                "chip.HorizontalAlignment = HorizontalAlignment.Right;\nchip.VerticalAlignment = VerticalAlignment.Bottom;"))
        { MinimumCardWidth = 300 });
        Content = new ScrollView { Id = "DesktopLayoutBasicsScroll", Content = document };
    }

    private static SampleCard Card(int index, string id, string title, string description, string code) =>
        new("BasicsCard." + id, title, description, code, new LayoutPreview(BasicsExample.CreatePreview(index)), 460);

    // Use the same real stacks and alignment properties as mobile. Fit their
    // natural layout into each card without clipping text in narrow columns.
    private sealed class LayoutPreview : ViewCollection
    {
        private readonly TransformView preview;
        private Size layoutSize;

        public LayoutPreview(View content) => Add(preview = new TransformView { Content = content });

        protected override Size MeasureCore(Size available, IMeasureContext context)
        {
            var width = NFloat.Max(340, available.Width);
            var measured = preview.Measure((width, NFloat.PositiveInfinity), context);
            layoutSize = (width, NFloat.Max(480, measured.Height));
            return available;
        }

        protected override void ArrangeCore(Rect rect, IMeasureContext context)
        {
            var scale = NFloat.Min(rect.Width / layoutSize.Width, rect.Height / layoutSize.Height);
            preview.Arrange((0, 0, layoutSize.Width, layoutSize.Height), context);
            preview.Transform = new AffineTransform(scale, 0, 0, scale,
                rect.Center.X - layoutSize.Width * scale / 2, rect.Y);
        }
    }
}
