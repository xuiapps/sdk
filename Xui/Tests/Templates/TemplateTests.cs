using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Xui.Tests.Templates;

public sealed class TemplateTests(TemplateFixture fixture) : IClassFixture<TemplateFixture>
{
    public static IEnumerable<object[]> Names => TemplateFixture.Names.Select(n => new object[] { n });
    public static IEnumerable<object[]> Builds => TemplateFixture.Names.SelectMany(n => TemplateFixture.Targets.Select(t => new object[] { n, t }));

    [Theory]
    [MemberData(nameof(Names))]
    public void NameIsAppliedToFilesNamespacesAndMobileIdentity(string name)
    {
        var app = Path.Combine(TemplateFixture.Apps, name);
        Assert.Equal(new[] { "Browser", "Desktop", "Emulator", "Mobile" }.Select(v => $"{name}.{v}.csproj").Order(),
            Directory.GetFiles(app, "*.csproj").Select(Path.GetFileName).Order());
        foreach (var project in Directory.GetFiles(app, "*.csproj"))
            foreach (var import in XDocument.Load(project).Descendants("Import"))
                Assert.True(File.Exists(Path.Combine(app, import.Attribute("Project")!.Value)), $"Missing import in {project}: {import}");
        var expectedNamespace = name.Replace('-', '_');
        Assert.Contains($"namespace {expectedNamespace};", File.ReadAllText(Path.Combine(app, "MainWindow.cs")));
        var targets = XDocument.Load(Path.Combine(app, $"{name}.targets"));
        Assert.Equal(expectedNamespace, targets.Descendants("RootNamespace").Single().Value);
        var id = targets.Descendants("ApplicationId").Single().Value;
        Assert.Equal("com.xuiapps.app" + Regex.Replace(name, "[^a-zA-Z0-9]", "").ToLowerInvariant(), id);
        Assert.Matches("^[a-z][a-z0-9]*(\\.[a-z][a-z0-9]*)+$", id);
        foreach (var file in Directory.EnumerateFiles(app, "*", SearchOption.AllDirectories)
            .Where(f => !Path.GetRelativePath(app, f).Split(Path.DirectorySeparatorChar).Any(p => p is "bin" or "obj") &&
                new[] { ".cs", ".csproj", ".targets", ".props" }.Contains(Path.GetExtension(f))))
        {
            var text = File.ReadAllText(file);
            Assert.DoesNotContain("BlankApp", text);
            Assert.DoesNotContain("XuiStarterNamespace", text);
            Assert.DoesNotContain("XuiStarterProjectName", text);
            Assert.DoesNotContain("ProjectReference", text);
        }
        var platform = File.ReadAllText(Path.Combine(app, "Platform.cs"));
        foreach (var symbol in new[] { "MACOS", "WINDOWS", "BROWSER", "ANDROID", "IOS", "EMULATOR", "DEVTOOLS" })
            Assert.Contains(symbol, platform);
        Assert.Contains("#if MACOS", platform);
        Assert.Contains("AddSingleton<IRuntime>", platform);
        Assert.Contains("public static class AppBootstrap", File.ReadAllText(Path.Combine(app, "Program.cs")));
        var plist = XDocument.Load(Path.Combine(app, "Platforms/iOS/Info.plist"));
        var sceneManifest = plist.Descendants("key").Single(key => key.Value == "UIApplicationSceneManifest").ElementsAfterSelf().First();
        Assert.Equal("dict", sceneManifest.Name.LocalName);
        var sceneDelegate = sceneManifest.Descendants("key").Single(key => key.Value == "UISceneDelegateClassName").ElementsAfterSelf().First();
        Assert.Equal("XUIIOSSceneDelegate", sceneDelegate.Value);
    }

    [Theory]
    [MemberData(nameof(Builds))]
    public void GeneratedAppBuildsFromPackages(string name, string target) => fixture.Build(name, target);
}
