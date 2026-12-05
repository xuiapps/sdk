using System.Runtime.CompilerServices;

namespace Xui.Tests.E2E.BlankApp;

public class StarterNavigationTest
{
    [Fact]
    public async Task DesktopStarterSwitchesPagesAndRetainsCounter()
    {
        await using var log = new TestLog(nameof(DesktopStarterSwitchesPagesAndRetainsCounter));
        await using var app = await RealApp.StartAsync("Xui/Apps/BlankApp/BlankApp.Desktop.csproj",
            workingDirectory: SolutionRoot(), testLog: log);
        await app.WaitForElementAsync("Home.Counter");
        await app.ScreenshotAsync();
        await Click("Menu.Counter");
        await Click("Counter.Increment");
        Assert.Contains(">1<", await app.ScreenshotAsync());
        await Click("Menu.About");
        await app.WaitForElementAsync("Page.About");
        await Click("Menu.Counter");
        Assert.Contains(">1<", await app.ScreenshotAsync());

        async Task Click(string id)
        {
            var root = await app.WaitForElementAsync(id);
            var target = root.FindById(id);
            Assert.NotNull(target);
            await app.ClickAsync(target.CenterX, target.CenterY);
        }
    }

    private static string SolutionRoot([CallerFilePath] string path = "") => RealApp.FindSolutionRoot(path);
}
