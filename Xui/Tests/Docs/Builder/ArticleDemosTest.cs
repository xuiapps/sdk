using System.Xml.Linq;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xui.Apps.DemoApp.Docs;
using Xui.Core.UI.Input;
using Xui.Docs;
using Xunit;

namespace Xui.Tests.Docs.Builder;

public sealed class ArticleDemosTest
{
    [Theory]
    [InlineData("https://xuiapps.com/playground.json", "https://xuiapps.com/playground/")]
    [InlineData("http://localhost:5080/playground.json", "http://localhost:5080/playground/")]
    [InlineData("https://xuiapps.github.io/sdk/playground.json", "https://xuiapps.github.io/sdk/playground/")]
    public void PlaygroundConfigurationResolvesOnTheServingSite(string configUrl, string expected)
    {
        var directory = Path.Combine(Path.GetTempPath(), "xui-playground-config-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            PlaygroundDemos.WriteConfiguration(directory, null);
            using var config = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, "playground.json")));
            Assert.Equal(expected, new Uri(new Uri(configUrl), config.RootElement.GetProperty("url").GetString()).AbsoluteUri);
            PlaygroundDemos.WriteConfiguration(directory, "http://localhost:5093/");
            using var custom = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, "playground.json")));
            Assert.Equal("http://localhost:5093/", custom.RootElement.GetProperty("url").GetString());
            Assert.Throws<InvalidDataException>(() => PlaygroundDemos.WriteConfiguration(directory, "javascript:alert(1)"));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Fact]
    public void RegionsUseSyntaxDirectivesAndRequireUniqueCompleteDeclarations()
    {
        const string source = """
            // #region Example
            #region Example
            public class Hello {
                #region Nested
                public string Text => "#endregion";
                #endregion
            }
            #endregion
            """;
        var code = ArticleDemos.ExtractRegion(source, "Example");
        Assert.Contains("public class Hello\n{", code);
        Assert.Contains("#region Nested", code);
        Assert.DoesNotContain("#region Example", code);
        Assert.Throws<InvalidDataException>(() => ArticleDemos.ExtractRegion(source, "Missing"));
        Assert.Throws<InvalidDataException>(() => ArticleDemos.ExtractRegion(source + "\n" + source, "Example"));
        Assert.Throws<InvalidDataException>(() => ArticleDemos.ExtractRegion("#region Broken\nclass C {\n#endregion", "Broken"));
    }

    public static IEnumerable<object[]> DemoIds => DocumentationDemos.All.Select(demo => new object[] { demo.Id });

    [Theory]
    [MemberData(nameof(DemoIds))]
    public void PublishedExampleIncludesCompilableCodeAndDeterministicSvg(string id)
    {
        var directory = Path.Combine(Path.GetTempPath(), "xui-demo-docs-" + Guid.NewGuid().ToString("N"));
        try
        {
            var demo = DocumentationDemos.Find(id);
            var stem = id.Replace('/', '-');
            var link = $"[Example](../../../../../Apps/DemoApp/Docs/{demo.Source}#{demo.Region})";
            var markdown = ArticleDemos.Expand(link + "\n", directory, "../../../../", "docs/canvas/fundamentals/index.md");
            Assert.Contains("```csharp", markdown);
            Assert.Contains($"../../../../wasm/?embed=1&amp;demo={id}", markdown);
            if (PlaygroundDemos.Supports(demo))
            {
                Assert.Contains($"data-playground-demo=\"{id}\"", markdown);
                Assert.Contains("Edit in VSCode Web", markdown);
            }
            else Assert.DoesNotContain("Edit in VSCode Web", markdown);
            Assert.DoesNotContain(link, markdown);
            Assert.DoesNotContain("// xui-demo:", markdown);
            var code = File.ReadAllText(Path.Combine(directory, stem + ".cs"));
            var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
                .Append(typeof(Xui.Core.UI.View).Assembly.Location).Distinct()
                // Analyzer internals link GPU IR sources; apps do not reference that assembly.
                .Where(path => path != typeof(Xui.CompileTime.ShaderProgramGenerator).Assembly.Location)
                .Select(path => MetadataReference.CreateFromFile(path));
            var compilation = CSharpCompilation.Create("StandaloneSnippet", [CSharpSyntaxTree.ParseText(code)], references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            // GPU snippets use the same shader generator as apps; verify generated members too.
            GeneratorDriver driver = CSharpGeneratorDriver.Create(new Xui.CompileTime.ShaderProgramGenerator().AsSourceGenerator(),
                new Xui.CompileTime.ControllerGenerator().AsSourceGenerator());
            driver.RunGeneratorsAndUpdateCompilation(compilation, out var generated, out var generatorDiagnostics);
            Assert.Empty(generatorDiagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
            Assert.Empty(generated.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
            var svg = File.ReadAllText(Path.Combine(directory, stem + ".svg"));
            Assert.Equal("svg", XDocument.Parse(svg).Root!.Name.LocalName);
            Assert.Equal(svg, ArticleDemos.Render(demo));
            Assert.Throws<InvalidDataException>(() => ArticleDemos.Expand(
                "[Missing](../../../../../Apps/DemoApp/Docs/Missing.cs#Example)", directory, "./", "docs/canvas/fundamentals/index.md"));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true); }
    }

    [Theory]
    [MemberData(nameof(DemoIds))]
    public void PlaygroundOpensTheOriginalSourceAndCompilesTheSelectedEntryWithoutGenerators(string id)
    {
        var demo = DocumentationDemos.Find(id);
        if (!PlaygroundDemos.Supports(demo))
        {
            Assert.Throws<InvalidOperationException>(() => PlaygroundDemos.WriteWorkspace(demo, "unused"));
            return;
        }
        var directory = Path.Combine(Path.GetTempPath(), "xui-playground-docs-" + Guid.NewGuid().ToString("N"));
        try
        {
            PlaygroundDemos.WriteWorkspace(demo, directory);
            using var config = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, "xui.player.json")));
            var sourcePath = config.RootElement.GetProperty("sources")[0].GetString()!;
            var source = File.ReadAllText(Path.Combine(directory, sourcePath));
            Assert.Equal(ArticleDemos.ReadSource("Xui/Apps/DemoApp/Docs/" + demo.Source), source);
            var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
                .Where(path => path != typeof(ArticleDemos).Assembly.Location && path != typeof(Xui.CompileTime.ShaderProgramGenerator).Assembly.Location)
                .Select(path => MetadataReference.CreateFromFile(path));
            var compilation = CSharpCompilation.Create("PlaygroundExample", [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp13))], references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            Assert.Empty(compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
            var entry = compilation.GetTypeByMetadataName(config.RootElement.GetProperty("entryType").GetString()!);
            Assert.NotNull(entry);
            Assert.Equal(Accessibility.Public, entry.DeclaredAccessibility);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true); }
    }

    [Fact]
    public void OnlyStandaloneLocalSourceLinksExpandAndUnmarkedSourcesProduceCodeOnly()
    {
        const string link = "[Catalog](../../../../../Apps/DemoApp/Docs/DocumentationDemos.cs)";
        const string article = "docs/canvas/fundamentals/index.md";
        var untouched = $"Read {link} for details.\n\n```markdown\n{link}\n```\n\n" +
            "[External](https://example.com/Example.cs#Example)\n\n![Image](Example.cs#Example)\n\n" +
            "`[Inline code](Example.cs#Example)`\n\n<!-- [Comment](Example.cs#Example) -->\n";
        Assert.Equal(untouched, ArticleDemos.Expand(untouched, "unused", "./", article));
        var expanded = ArticleDemos.Expand($"# Before\n\n{link}\n\nBetween\n\n{link}\n\nAfter", "unused", "./", article);
        Assert.Contains("public static class DocumentationDemos", expanded);
        Assert.DoesNotContain("docs-demo", expanded);
        Assert.DoesNotContain(link, expanded);
        Assert.StartsWith("# Before\n\n```csharp", expanded);
        Assert.Contains("```\n\nBetween\n\n```csharp", expanded);
        Assert.EndsWith("```\n\nAfter", expanded);
    }

    [Fact]
    public void DemoMetadataMustBeARealCommentForTheRegisteredSourceAndRegion()
    {
        const string path = "Xui/Apps/DemoApp/Docs/Canvas/Fundamentals/Example1.cs";
        const string comment = "// xui-demo: canvas/fundamentals/example1";
        Assert.Null(ArticleDemos.FindDemo("class C { string s = \"// xui-demo: invalid\"; }", path, "CanvasFundamentals"));
        Assert.Null(ArticleDemos.FindDemo("/* // xui-demo: invalid */", path, "CanvasFundamentals"));
        Assert.Equal("canvas/fundamentals/example1", ArticleDemos.FindDemo(comment, path, "CanvasFundamentals")!.Id);
        Assert.Equal("canvas/fundamentals/example1", ArticleDemos.FindDemo(comment, path, "")!.Id);
        Assert.Null(ArticleDemos.FindDemo(comment, path, "OtherRegion"));
        Assert.Throws<InvalidDataException>(() => ArticleDemos.FindDemo(comment + "\n" + comment, path, "CanvasFundamentals"));
        Assert.Throws<InvalidDataException>(() => ArticleDemos.FindDemo(comment, "Another.cs", "CanvasFundamentals"));
        Assert.Throws<ArgumentException>(() => ArticleDemos.FindDemo("// xui-demo: unknown", path, "CanvasFundamentals"));
    }

    [Fact]
    public void LiveViewChangesPaintOnceForACompletePointerDispatch()
    {
        var demo = DocumentationDemos.Find("canvas/fundamentals/example1");
        var view = demo.Create();
        var initial = ArticleDemos.Render(demo);
        var pointer = new PointerEventRef(PointerEventType.Down, 1, 1, true, default, [], []);
        view.OnPointerEvent(ref pointer, EventPhase.Tunnel);
        view.OnPointerEvent(ref pointer, EventPhase.Bubble);
        var changed = ArticleDemos.Render(demo with { Create = () => view });
        Assert.NotEqual(initial, changed);
        view.OnPointerEvent(ref pointer, EventPhase.Bubble);
        Assert.Equal(initial, ArticleDemos.Render(demo with { Create = () => view }));
    }
}
