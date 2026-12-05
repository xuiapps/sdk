using System.Net;
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.Extensions.DependencyInjection;
using Xui.Apps.DemoApp.Docs;
using Xui.Runtime.Software;
using Xui.Runtime.Software.Actual;

namespace Xui.Docs;

internal static class ArticleDemos
{
    // Resolve links against repository paths, even when articles run from staged build output.
    private static readonly Uri SourceRoot = new("https://source.invalid/");

    internal static string Expand(string markdown, string outputDirectory, string siteRoot, string articlePath)
    {
        var document = Markdown.Parse(markdown);
        foreach (var paragraph in document.OfType<ParagraphBlock>().Reverse())
        {
            // Only a standalone Markdown link is an include. Links in prose, code fences,
            // images and external URLs retain their ordinary Markdown meaning.
            if (paragraph.Inline?.FirstChild is not LinkInline { IsImage: false, Url: { } url } link ||
                paragraph.Inline.LastChild != link || link.IsAutoLink ||
                Uri.TryCreate(url, UriKind.Absolute, out _) || url.StartsWith('/')) continue;
            var target = new Uri(new Uri(SourceRoot, "Xui/Docs/Content/" + articlePath), url);
            var sourcePath = Uri.UnescapeDataString(target.AbsolutePath).TrimStart('/');
            if (!sourcePath.EndsWith(".cs", StringComparison.Ordinal) || target.Query.Length != 0) continue;
            var region = Uri.UnescapeDataString(target.Fragment.TrimStart('#'));
            var source = ReadSource(sourcePath);
            var code = region.Length == 0
                ? CSharpSyntaxTree.ParseText(source).GetRoot().NormalizeWhitespace(indentation: "    ", eol: "\n").ToFullString().Trim()
                : ExtractRegion(source, region);
            var demo = FindDemo(source, sourcePath, region);
            var replacement = demo is null ? $"```csharp\n{code}\n```" : ExpandDemo(demo, code, outputDirectory, siteRoot);
            markdown = markdown[..paragraph.Span.Start] + replacement + markdown[(paragraph.Span.End + 1)..];
        }
        return markdown;
    }

    private static string ReadSource(string sourcePath)
    {
        var assembly = typeof(ArticleDemos).Assembly;
        var resource = assembly.GetManifestResourceNames()
            .SingleOrDefault(name => name.Replace('\\', '/') == "SnippetSources/" + sourcePath)
            ?? throw new InvalidDataException($"Snippet source '{sourcePath}' is not embedded. Check the relative Markdown link and the EmbeddedResource entries in Xui.Docs.csproj.");
        using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
        return reader.ReadToEnd();
    }

    internal static DocumentationDemo? FindDemo(string source, string sourcePath, string region)
    {
        const string prefix = "// xui-demo:";
        var ids = CSharpSyntaxTree.ParseText(source).GetRoot().DescendantTrivia()
            .Where(trivia => trivia.IsKind(SyntaxKind.SingleLineCommentTrivia))
            .Select(trivia => trivia.ToString())
            .Where(comment => comment.StartsWith(prefix, StringComparison.Ordinal))
            .Select(comment => comment[prefix.Length..].Trim()).ToArray();
        if (ids.Length == 0) return null;
        if (ids.Length != 1) throw new InvalidDataException($"Expected one xui-demo comment in {sourcePath}.");
        var demo = DocumentationDemos.Find(ids[0]);
        if (sourcePath != "Xui/Apps/DemoApp/Docs/" + demo.Source)
            throw new InvalidDataException($"Demo {demo.Id} is registered for {demo.Source}, not {sourcePath}.");
        // Other regions in the same file can be included as code without repeating the demo.
        return region.Length == 0 || region == demo.Region ? demo : null;
    }

    private static string ExpandDemo(DocumentationDemo demo, string code, string outputDirectory, string siteRoot)
    {
        var stem = demo.Id.Replace('/', '-');
        Directory.CreateDirectory(outputDirectory);
        File.WriteAllText(Path.Combine(outputDirectory, stem + ".cs"), code + "\n");
        File.WriteAllText(Path.Combine(outputDirectory, stem + ".svg"), Render(demo));
        var title = WebUtility.HtmlEncode(demo.Title);
        // Slashes are valid in a query value; escape each segment to keep demo paths readable.
        var demoPath = string.Join("/", demo.Id.Split('/').Select(Uri.EscapeDataString));
        var url = $"{siteRoot}wasm/?embed=1&demo={demoPath}";
        // Markdown is expanded before rendering and publication, so AI readers get
        // exactly the same code and asset URLs as the HTML article.
        return $"""
            <div class="docs-demo-layout">

            ```csharp
            {code}
            ```

            <figure class="docs-demo" data-demo-url="{WebUtility.HtmlEncode(url)}">
            <div class="docs-demo-stage">
            <img src="{stem}.svg" width="400" height="600" alt="{title}: initial rendered view" />
            <button type="button" class="docs-demo-start" hidden><span class="docs-demo-pill">Start demo</span></button>
            </div>
            <div class="docs-demo-actions">
            <button type="button" class="docs-demo-close" hidden>Close demo</button>
            <span class="docs-demo-status" role="status" aria-live="polite"></span>
            </div>
            <figcaption>{title} · <a href="{stem}.cs">C# source</a> · <a href="{stem}.svg">SVG</a> · <a href="{WebUtility.HtmlEncode(url)}">Open demo</a></figcaption>
            </figure>

            </div>

            """;
    }

    internal static string ExtractRegion(string source, string name)
    {
        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var regions = root.DescendantTrivia(descendIntoTrivia: true).Select(trivia => trivia.GetStructure())
            .OfType<RegionDirectiveTriviaSyntax>()
            .Where(region => region.ToString()["#region".Length..].Trim() == name).ToArray();
        if (regions.Length != 1) throw new InvalidDataException($"Expected exactly one #region {name}; found {regions.Length}.");
        var start = regions[0];
        var end = start.GetRelatedDirectives().OfType<EndRegionDirectiveTriviaSyntax>().SingleOrDefault()
            ?? throw new InvalidDataException($"Missing #endregion for {name}.");
        var syntax = CSharpSyntaxTree.ParseText(source[start.FullSpan.End..end.FullSpan.Start]);
        if (syntax.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error))
            throw new InvalidDataException($"Region {name} must contain complete C# declarations, including any required usings.");
        return syntax.GetRoot().NormalizeWhitespace(indentation: "    ", eol: "\n").ToFullString().Trim();
    }

    internal static string Render(DocumentationDemo demo)
    {
        using var services = new ServiceCollection()
            .AddSingleton<Xui.Core.Actual.IRuntime>(new Xui.Runtime.Test.Actual.TestPlatform())
            .AddSingleton<Xui.Core.DI.IDeviceInfo>(new Xui.Runtime.Test.Actual.TestDeviceInfo
            { Platform = Xui.Core.DI.DevicePlatform.Browser })
            .AddSingleton<Xui.Core.Canvas.IFontSource>(Xui.Core.Fonts.Inter.Source)
            .BuildServiceProvider();
        using var window = new Xui.Core.Abstract.Window(services)
        {
            DisplayArea = new(0, 0, DocumentationDemo.Width, DocumentationDemo.Height),
            SafeArea = new(0, 0, DocumentationDemo.Width, DocumentationDemo.Height),
            Content = demo.Create()
        };
        try
        {
            return new SVGDocument
            {
                Content = window.RootView,
                Size = (DocumentationDemo.Width, DocumentationDemo.Height),
                FontUris = Xui.Core.Fonts.Inter.URIs,
                FontResolver = new EmbeddedFonts()
            }.ToSVG();
        }
        finally
        {
            // Match page removal: release subscriptions and other activation-scoped work.
            window.RootView.Content = null;
        }
    }

    private sealed class EmbeddedFonts : SvgDrawingContext.SvgFontResolver
    {
        public override SvgDrawingContext.Resolved Resolve(Xui.Runtime.Software.Font.FontFace face, Uri? uri) =>
            new(SvgDrawingContext.SvgFontMode.Embedded, null);
    }
}
