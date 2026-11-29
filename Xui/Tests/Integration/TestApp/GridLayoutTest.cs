using Xui.Core.UI;
using Xui.Apps.TestApp;
using Xui.Apps.TestApp.Pages.Grid;
using Xui.Runtime.Test;

namespace Xui.Tests.Integration.TestApp;

public class GridLayoutTest
{
    [Theory, MemberData(nameof(IntegrationRuntimeVariants.All), MemberType = typeof(IntegrationRuntimeVariants))]
    public void Grid_Scenarios(TestRuntimeVariant runtimeVariant)
    {
        using var app = IntegrationRuntimeVariants.CreateApp<Application, MainWindow>((1280, 860), runtimeVariant,
            SourcePath(), nameof(Grid_Scenarios));
        app.Run(() =>
        {
            app.Prepare();
            app.MarkdownHeading("Grid Layout scenarios", 1);
            if (runtimeVariant == TestRuntimeVariant.Desktop)
            {
                app.Tap("GridLayout");
                app.RequireView("Example.DesktopGridExample", "opening the grid card page");
                foreach (var id in new[] { "Fixed", "Gaps", "Fractional", "Auto", "Spanning", "Areas", "Flow", "Alignment", "MinMax", "Container", "Nested", "Scroll" })
                    app.RequireView("GridCard." + id, "checking all grid examples are present");
                foreach (var section in new[] { "Tracks & Spacing", "Placement & Alignment", "Constraints & Composition" })
                {
                    app.Reveal("GallerySection." + section);
                    app.Snapshot(section.Replace(" & ", "."));
                }
                app.Back();
                Assert.Null(app.Window.RootView.FindViewById("Example.DesktopGridExample"));
                app.Snapshot("HomePage");
                return;
            }
            var grid = app.Open<GridExample>("GridLayout");
            app.Snapshot("GridLayout.Home");
            for (var index = 0; index < grid.SectionCount; index++)
            {
                // Routed mobile swipe/scroll negotiation is covered by GridCardsTest.
                grid.SelectSection(index); app.Advance(TimeSpan.FromMilliseconds(400));
                Assert.Equal(index, grid.SelectedSectionIndex);
                app.Snapshot(grid.GetSectionName(index).Replace(" ", "."));
            }
            app.Back();
            Assert.Null(app.Window.RootView.FindViewById("Example.GridExample"));
            app.Snapshot("HomePage");
        });
    }
    private static string SourcePath([System.Runtime.CompilerServices.CallerFilePath] string path = "") => path;
}
