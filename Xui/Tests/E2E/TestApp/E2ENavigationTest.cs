using System.Runtime.CompilerServices;
using Xui.Middleware.DevTools.Client;

namespace Xui.Tests.E2E.TestApp;

/// <summary>Exercises the desktop gallery through a real native window and routed input.</summary>
public class E2ENavigationTest
{
    private const string TestAppProject = "Xui/Apps/TestApp/TestApp.Desktop.csproj";
    private static string SolutionRoot([CallerFilePath] string path = "") => RealApp.FindSolutionRoot(path);

    [Fact]
    public async Task DesktopShellOpensAndSwitchesDemosWithoutLosingNavigation()
    {
        await using var log = new TestLog(nameof(DesktopShellOpensAndSwitchesDemosWithoutLosingNavigation));
        await using var app = await RealApp.StartAsync(TestAppProject, workingDirectory: SolutionRoot(), testLog: log);
        var home = await app.WaitForElementAsync("DesktopOverview");
        Assert.NotNull(home.FindById("DesktopDemoShell"));
        await Task.Delay(650); // Let the native display link fill the cadence sample window.
        var homeSvg = await app.ScreenshotAsync();
        Assert.Matches(@">\d+ FPS<", homeSvg);
        foreach (var (menu, destination) in new[] {
            ("CanvasTests", "Example.CanvasTestsExample"), ("GridLayout", "Example.GridExample"),
            ("TextBox", "NameBox"), ("DesignSystem", "Example.DesignSystemExample"),
            ("AnimatedHeart", "CanvasAnimations.Heart"), ("3D", "ThreeDSurface") })
        {
            await Click(app, menu, "DesktopSidebar");
            var page = await app.WaitForElementAsync(destination);
            Assert.NotNull(page.FindById("DesktopSidebar"));
            Assert.Null(page.FindById("DesktopOverview"));
            // DevTools' SVG capture cannot replay native image resources used by
            // the color wheel or GPU surface. Inspect those live native views instead.
            if (menu is not "DesignSystem" and not "3D") await app.ScreenshotAsync();
        }
        var lastPage = await app.WaitForElementAsync("Back");
        var demos = lastPage.FindById("Back");
        Assert.NotNull(demos);
        Assert.True(demos.CenterY < 56, "DEMOS should be a title-bar breadcrumb.");
        await app.ClickAsync(demos.CenterX, demos.CenterY);
        await app.WaitForElementAsync("DesktopOverview");
    }

    [Fact]
    public async Task SampleSelectionSurvivesSwitchingDemos()
    {
        await using var log = new TestLog(nameof(SampleSelectionSurvivesSwitchingDemos));
        await using var app = await RealApp.StartAsync(TestAppProject, workingDirectory: SolutionRoot(), testLog: log);
        await app.WaitForElementAsync("DesktopOverview");
        await Click(app, "CanvasTests", "DesktopSidebar");
        await app.WaitForElementAsync("DesktopSample.FillRect");
        await Click(app, "DesktopSample.QuadraticCurve", "DesktopSamples");
        await app.WaitForElementAsync("CanvasCard.QuadraticCurve");
        await Click(app, "GridLayout", "DesktopSidebar");
        await app.WaitForElementAsync("Example.GridExample");
        await Click(app, "DesktopSample.MinMax tracks", "DesktopSamples");
        await app.WaitForElementAsync("CanvasCard.MinMax tracks");
        await Click(app, "CanvasTests", "DesktopSidebar");
        var returned = await app.WaitForElementAsync("CanvasCard.QuadraticCurve");
        Assert.Null(returned.FindById("CanvasCard.FillRect"));
        await app.ScreenshotAsync();
    }

    private static async Task Click(RealApp app, string id, string viewportId)
    {
        for (var attempt = 0; attempt < 12; attempt++)
        {
            var root = await app.WaitForElementAsync(id);
            var target = root.FindById(id);
            var viewport = root.FindById(viewportId);
            Assert.NotNull(target); Assert.NotNull(viewport);
            var top = viewport.CenterY - viewport.H / 2;
            var bottom = viewport.CenterY + viewport.H / 2;
            if (target.CenterY >= top + 16 && target.CenterY <= bottom - 16)
            {
                await app.ClickAsync(target.CenterX, target.CenterY);
                return;
            }
            var direction = target.CenterY < top + 16 ? 1 : -1;
            nfloat start = viewport.CenterY - direction * viewport.H * (nfloat)0.3;
            nfloat end = viewport.CenterY + direction * viewport.H * (nfloat)0.3;
            await app.PointerAsync("start", viewport.CenterX, start);
            await app.PointerAsync("move", viewport.CenterX, start + direction * 12);
            await app.PointerAsync("move", viewport.CenterX, end);
            await Task.Delay(200); // Hold to prevent a fling in the live native run loop.
            await app.PointerAsync("end", viewport.CenterX, end);
            await Task.Delay(100);
        }
        Assert.Fail($"Could not reveal '{id}' inside '{viewportId}'.");
    }
}
