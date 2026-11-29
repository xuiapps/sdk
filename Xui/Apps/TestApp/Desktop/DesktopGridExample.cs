using Xui.Apps.TestApp.Pages.Grid.Tests;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using NFloat = System.Runtime.InteropServices.NFloat;
using static Xui.Apps.TestApp.Desktop.DesktopGallery;

namespace Xui.Apps.TestApp.Desktop;

internal sealed class DesktopGridExample : Example, IDesktopFullPage
{
    public DesktopGridExample()
    {
        Title = "Grid layout";
        var document = new VerticalStack { Margin = (28, 28, 40, 28) };
        document.Add(new Introduction("TWO-DIMENSIONAL LAYOUT", Title,
            "Arrange views in rows and columns with a CSS-style Grid API.",
            "Explore 12 live layouts, from fixed tracks to nested compositions."));
        document.Add(Group("Tracks & Spacing", "Choose how rows and columns share the available space.",
            Card<BasicFixedGridTest>("Fixed", "Fixed tracks", "Explicit column and row sizes create a predictable grid.",
                "TemplateColumns = [100, 100, 100];\nTemplateRows = [60, 60, 60];"),
            Card<GapsGridTest>("Gaps", "Row & column gaps", "Space between tracks stays independent of the cells.",
                "ColumnGap = 12;\nRowGap = 8;"),
            Card<FractionalGridTest>("Fractional", "Fractional units", "Combine a fixed column with a 1 : 2 share of the remaining width.",
                "TemplateColumns = [80, Fr(1), Fr(2)];"),
            Card<AutoTracksGridTest>("Auto", "Content-sized tracks", "Auto tracks respond to the natural size of their content.",
                "TemplateColumns = [Auto, Auto, Auto];")));
        document.Add(Group("Placement & Alignment", "Place cells explicitly, let them flow, or give an area a name.",
            Card<SpanningCellsTest>("Spanning", "Spanning cells", "Let a view stretch across multiple rows or columns.",
                "view[Grid.ColumnStart] = 1;\nview[Grid.ColumnSpan] = 2;"),
            Card<NamedAreasTest>("Areas", "Named areas", "Describe a page with a header, sidebar, main area and footer.",
                "TemplateAreas = [\"header header\", \"sidebar main\", \"footer footer\"];"),
            Card<AutoFlowTest>("Flow", "Automatic placement", "Unpositioned items fill the grid in order, including implicit rows.",
                "TemplateColumns = [Fr(1), Fr(1), Fr(1), Fr(1)];\nAutoRows = 52;"),
            Card<AlignmentTest>("Alignment", "Cell alignment", "Compare start, center, end and stretch within the same tracks.",
                "view.HorizontalAlignment = HorizontalAlignment.Center;")));
        document.Add(Group("Constraints & Composition", "Combine grids with size limits, nesting and scrolling.",
            Card<MinMaxTracksTest>("MinMax", "Bounded tracks", "Set lower and upper limits while leaving room for content.",
                "TemplateColumns = [MinMax(60, 200), MinMax(80, 160), FitContent(120)];"),
            Card<FixedContainerTest>("Container", "A fixed container", "Fractional tracks divide a bounded container into proportional areas.",
                "TemplateColumns = [Fr(1), Fr(2), Fr(1)];"),
            Card<NestedGridsTest>("Nested", "Nested grids", "Each child grid defines its own rows, columns and spacing.",
                "outerGrid.Add(innerGrid);"),
            Card<ScrollableGridTest>("Scroll", "Scrollable grid", "Scroll inside this preview to explore all 20 rows.",
                "new ScrollView { Content = grid };")));
        Content = new ScrollView { Id = "DesktopGridScroll", Content = document };
    }

    private static Section Group(string title, string description, params SampleCard[] cards) =>
        new(title, description, cards) { MinimumCardWidth = 360 };

    private static SampleCard Card<T>(string id, string title, string description, string code) where T : View, new() =>
        new("GridCard." + id, title, description, code, new LayoutPreview(new T()), 300);

    // Keep the original examples live, including the nested scroll view. A minimum
    // layout width makes their fixed tracks readable even in a narrow window.
    private sealed class LayoutPreview : ViewCollection
    {
        private readonly TransformView preview;
        private Size layoutSize;

        public LayoutPreview(View content) => Add(preview = new TransformView { Content = content });

        protected override Size MeasureCore(Size available, IMeasureContext context)
        {
            layoutSize = (NFloat.Max(400, available.Width), 340);
            preview.Measure(layoutSize, context);
            return available;
        }

        protected override void ArrangeCore(Rect rect, IMeasureContext context)
        {
            var scale = NFloat.Min(rect.Width / layoutSize.Width, rect.Height / layoutSize.Height);
            preview.Arrange((0, 0, layoutSize.Width, layoutSize.Height), context);
            preview.Transform = new AffineTransform(scale, 0, 0, scale,
                rect.Center.X - layoutSize.Width * scale / 2, rect.Center.Y - layoutSize.Height * scale / 2);
        }
    }
}
