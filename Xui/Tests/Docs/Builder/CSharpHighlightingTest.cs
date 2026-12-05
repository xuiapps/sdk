using System.Net;
using System.Text.RegularExpressions;
using Markdig;
using Markdig.Renderers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xui.Docs;
using Xunit;

namespace Xui.Tests.Docs.Builder;

public sealed class CSharpHighlightingTest
{
    [Theory]
    [InlineData("// Preserve spacing\npublic virtual void Quit();\n")]
    [InlineData("var text = \"<script>alert('x')</script>\";\nvar count = 42;\n")]
    [InlineData("public readonly ref struct Buffer<T> { public T this[int index] => default; }")]
    [InlineData("var text = $\"Hi {name}\";\nvar raw = \"\"\"<div>raw</div>\"\"\";")]
    public void HighlightsSyntaxWithoutChangingOrExecutingCode(string code)
    {
        var html = CSharpHighlighting.Render(code);
        var plain = WebUtility.HtmlDecode(Regex.Replace(html, "<[^>]+>", ""));
        Assert.Equal(code, plain);
        Assert.DoesNotContain("<script>", html);
        Assert.DoesNotContain("<div>", html);
        Assert.Contains("class=\"cs-", html);
    }

    [Fact]
    public async Task LinksOverloadsAndIdenticalSignaturesToTheirOwnMemberSections()
    {
        var scratch = Path.Combine(Path.GetTempPath(), "xui-highlight-" + Guid.NewGuid().ToString("N"));
        try
        {
            var compilation = CSharpCompilation.Create("Example", [CSharpSyntaxTree.ParseText("""
                namespace Example;
                public class First
                {
                    public virtual void Quit() {}
                    public void Quit(int code) {}
                }
                public class Second { public virtual void Quit() {} }
                public readonly record struct Point(int X);
                """, new CSharpParseOptions(documentationMode: DocumentationMode.Diagnose))],
                [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            var pages = await ApiReference.ExportAsync(compilation, scratch);
            var page = Assert.Single(pages, p => p.Types is not null);
            var markdown = await File.ReadAllTextAsync(Path.Combine(scratch, page.File));
            var pipeline = new MarkdownPipelineBuilder().Build();
            using var writer = new StringWriter();
            var renderer = new HtmlRenderer(writer);
            pipeline.Setup(renderer);
            renderer.ObjectRenderers.Insert(0, new CSharpHighlighting.Renderer(page.Snippets));
            renderer.Render(Markdown.Parse(markdown, pipeline));
            var html = writer.ToString();
            Assert.Contains("<span class=\"cs-modifier\">virtual</span>", html);
            Assert.Contains("<span class=\"cs-keyword\">void</span>", html);
            var anchors = new HashSet<string>();
            foreach (var typeName in new[] { "Example.First", "Example.Second" })
                foreach (var method in compilation.GetTypeByMetadataName(typeName)!.GetMembers("Quit"))
                {
                    var anchor = ApiReference.Anchor(method);
                    anchors.Add(anchor);
                    Assert.Contains($"<a class=\"cs-link cs-member\" href=\"#{anchor}\">Quit</a>", html);
                    Assert.Equal(2, Regex.Matches(html, $"class=\"cs-link cs-member\" href=\"#{anchor}\"").Count);
                    Assert.Contains($"id=\"{anchor}\"", html);
                    Assert.Contains($"](#{anchor})", markdown);
                }
            Assert.Equal(3, anchors.Count);
            Assert.Contains("### [`void First.Quit()`]", markdown);
            Assert.Contains("```csharp\npublic virtual void Quit();\n```", markdown.ReplaceLineEndings("\n"));
            Assert.Contains("public Point(int X);", markdown);
            Assert.Contains("public int X { get; init; }", markdown);
            Assert.DoesNotContain("cs-keyword", markdown);
            Assert.DoesNotContain("cs-link", await File.ReadAllTextAsync(Path.Combine(scratch, "index.cs")));
        }
        finally { if (Directory.Exists(scratch)) Directory.Delete(scratch, recursive: true); }
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void MarkdownSourceOffsetsAndLinksWorkWithEitherLineEnding(string newline)
    {
        const string code = "public class App\n{\n    public void Quit();\n}";
        var markdown = string.Join(newline, "# Example", "", "```csharp", code.Replace("\n", newline), "```", "");
        var snippet = new CSharpHighlighting.Snippet(code,
            [new(code.IndexOf("Quit", StringComparison.Ordinal), 4, "#quit")], markdown.IndexOf("```", StringComparison.Ordinal));
        using var writer = new StringWriter();
        var renderer = new HtmlRenderer(writer);
        renderer.ObjectRenderers.Insert(0, new CSharpHighlighting.Renderer([snippet]));
        renderer.Render(Markdown.Parse(markdown));
        Assert.Contains("<a class=\"cs-link cs-member\" href=\"#quit\">Quit</a>", writer.ToString());
    }

    [Fact]
    public async Task ResolvesTypeReferencesAcrossAssembliesWithoutGuessingFromNames()
    {
        var scratch = Path.Combine(Path.GetTempPath(), "xui-type-links-" + Guid.NewGuid().ToString("N"));
        try
        {
            var core = Compile("Xui.Core", """
                namespace Xui.Actual
                {
                    public interface IRunLoop {}
                    public interface IRuntime {}
                    public class Box<T> { public class Nested {} }
                }
                namespace Xui.Abstract { public interface IRunLoop {} }
                """);
            var external = Compile("Other", "namespace Other { public interface IRunLoop {} }");
            var app = Compile("Xui.Emulator", """
                using Xui.Actual;
                using Loop = Xui.Actual.IRunLoop;
                namespace Xui.Emulator;
                public class Platform(IRuntime host) : IRuntime
                {
                    public IRunLoop MainLoop { get; }
                    public IRunLoop Create() => null;
                    public Loop Alias(Loop value) => value;
                    public Box<IRunLoop>.Nested Field;
                    public Xui.Abstract.IRunLoop Different { get; }
                    public Other.IRunLoop External { get; }
                    public IRunLoop this[IRunLoop key] => key;
                    public void Constrained<T>() where T : IRunLoop {}
                    public void ParameterNamedLikeType(int IRunLoop) {}
                }
                public record Snapshot(IRunLoop Loop);
                """, core.ToMetadataReference(), external.ToMetadataReference());
            Assert.Empty(app.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));
            // Deliberately register the referring assembly first. Unanalyzed
            // libraries must remain plain text even when a short name matches.
            var catalog = ApiReference.TypeLinks([app, core]);
            var pages = await ApiReference.ExportAsync(app, scratch, catalog);
            var snippets = Assert.Single(pages, page => page.Types is not null).Snippets!;
            var loop = core.GetTypeByMetadataName("Xui.Actual.IRunLoop")!;
            var href = "../../xui-core/xui-actual/#" + ApiReference.Anchor(loop);
            var platform = snippets.First(s => s.Code.StartsWith("public class Platform", StringComparison.Ordinal));
            Assert.Contains(platform.Links, link => link.Href == href && platform.Code.Substring(link.Start, link.Length) == "IRunLoop");
            Assert.Contains(platform.Links, link => link.Href == href && platform.Code.Substring(link.Start, link.Length) == "Loop");
            foreach (var name in new[] { "IRuntime", "Box", "Nested" })
                Assert.Contains(platform.Links, link => link.Href.StartsWith("../../xui-core/xui-actual/#", StringComparison.Ordinal) && platform.Code.Substring(link.Start, link.Length) == name);
            var otherLoop = core.GetTypeByMetadataName("Xui.Abstract.IRunLoop")!;
            Assert.Contains(platform.Links, link => link.Href == "../../xui-core/xui-abstract/#" + ApiReference.Anchor(otherLoop));
            var externalStart = platform.Code.IndexOf("Other.IRunLoop", StringComparison.Ordinal) + "Other.".Length;
            var parameterStart = platform.Code.IndexOf("int IRunLoop", StringComparison.Ordinal) + "int ".Length;
            Assert.DoesNotContain(platform.Links, link => link.Start == externalStart || link.Start == parameterStart);
            foreach (var code in new[] { "public IRunLoop Create();", "public IRunLoop MainLoop { get; }", "public Snapshot(IRunLoop Loop);", "public IRunLoop Loop { get; init; }" })
            {
                var snippet = Assert.Single(snippets, snippet => snippet.Code == code);
                Assert.Contains(snippet.Links, link => link.Href == href);
                Assert.Contains($"href=\"{href}\">IRunLoop</a>", CSharpHighlighting.Render(snippet.Code, snippet.Links));
            }
        }
        finally { if (Directory.Exists(scratch)) Directory.Delete(scratch, recursive: true); }

        static CSharpCompilation Compile(string name, string source, params MetadataReference[] references) =>
            CSharpCompilation.Create(name, [CSharpSyntaxTree.ParseText(source)],
                new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) }.Concat(references),
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    }
}
