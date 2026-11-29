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
        // Startup and display-link scheduling vary under build/test load. Wait
        // for an actual cadence sample rather than assuming 650 ms is enough.
        var sampling = System.Diagnostics.Stopwatch.StartNew();
        string homeSvg;
        do
        {
            await app.InvalidateAsync();
            await Task.Delay(100);
            homeSvg = await app.ScreenshotAsync();
        }
        while (!System.Text.RegularExpressions.Regex.IsMatch(homeSvg, @">\d+ FPS<") && sampling.Elapsed < TimeSpan.FromSeconds(5));
        Assert.Matches(@">\d+ FPS<", homeSvg);
        Assert.Contains("data:image/png;base64,", homeSvg);
        foreach (var (menu, destination) in new[] {
            ("CanvasTests", "Example.DesktopCanvasExample"), ("GridLayout", "Example.DesktopGridExample"),
            ("TextBox", "NameBox"), ("DesignSystem", "Example.DesignSystemExample"),
            ("AnimatedHeart", "CanvasAnimations.Heart"), ("3D", "ThreeDSurface") })
        {
            await Click(app, menu, "DesktopSidebar");
            var page = await app.WaitForElementAsync(destination);
            Assert.NotNull(page.FindById("DesktopSidebar"));
            Assert.Null(page.FindById("DesktopOverview"));
            await app.ScreenshotAsync();
        }
        var lastPage = await app.WaitForElementAsync("Back");
        var demos = lastPage.FindById("Back");
        Assert.NotNull(demos);
        Assert.True(demos.CenterY < 56, "DEMOS should be a title-bar breadcrumb.");
        await app.ClickAsync(demos.CenterX, demos.CenterY);
        await app.WaitForElementAsync("DesktopOverview");
    }

    [Fact]
    public async Task CardScrollPositionSurvivesSwitchingDemos()
    {
        await using var log = new TestLog(nameof(CardScrollPositionSurvivesSwitchingDemos));
        await using var app = await RealApp.StartAsync(TestAppProject, workingDirectory: SolutionRoot(), testLog: log);
        await app.WaitForElementAsync("DesktopOverview");
        await Click(app, "CanvasTests", "DesktopSidebar");
        var initial = await app.WaitForElementAsync("CanvasCard.FillRect");
        var card = initial.FindById("CanvasCard.FillRect");
        var viewport = initial.FindById("DesktopCanvasScroll");
        Assert.NotNull(card); Assert.NotNull(viewport);
        // Drag through the page padding so interactive canvas samples cannot
        // capture the gesture. The first move negotiates scroll capture.
        var x = viewport.CenterX - viewport.W / 2 + 8;
        var start = viewport.CenterY + viewport.H * (nfloat)0.2;
        var end = viewport.CenterY - viewport.H * (nfloat)0.2;
        await app.PointerAsync("start", x, start);
        await app.PointerAsync("move", x, start - 12);
        await app.PointerAsync("move", x, end);
        await Task.Delay(200); // Release without inertia before comparing positions.
        await app.PointerAsync("end", x, end);
        var before = (await app.WaitForElementAsync("CanvasCard.FillRect")).FindById("CanvasCard.FillRect");
        Assert.NotNull(before);
        Assert.True(card.CenterY - before.CenterY > 100, "The Canvas page must scroll before testing restoration.");
        await Click(app, "GridLayout", "DesktopSidebar");
        await app.WaitForElementAsync("Example.DesktopGridExample");
        await Click(app, "CanvasTests", "DesktopSidebar");
        var returned = (await app.WaitForElementAsync("CanvasCard.FillRect")).FindById("CanvasCard.FillRect");
        Assert.NotNull(returned);
        Assert.InRange(Math.Abs(returned.CenterY - before.CenterY), 0, 1);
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
