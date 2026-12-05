using System.Runtime.CompilerServices;
using Xui.Docs;
using Xunit;

namespace Xui.Tests.Docs.Builder;

public sealed class MarkdownSiteTest : IDisposable
{
    private readonly string scratch = Path.Combine(Path.GetTempPath(), "xui-doc-pages-" + Guid.NewGuid().ToString("N"));
    private string Inputs => Path.Combine(scratch, "inputs");
    private string Output => Path.Combine(scratch, "site");
    private const string Markdown = "# First page\n\n[Next](../next/index.md#details)\n\n![Diagram](diagram.svg)\n\n```csharp\nvar text = \"<Xui>\";\n```\n";

    public MarkdownSiteTest()
    {
        foreach (var folder in new[] { "Pages", "Assets", "Layouts", "Content/docs/first", "Content/docs/next" })
            Directory.CreateDirectory(Path.Combine(Inputs, folder));
        var source = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(SourcePath())!, "../../../Docs/Layouts"));
        foreach (var file in Directory.GetFiles(source)) File.Copy(file, Path.Combine(Inputs, "Layouts", Path.GetFileName(file)));
        File.WriteAllText(Path.Combine(Inputs, "Pages/index.html"), "<html>{{header}}<main>Home</main>{{footer}}</html>");
        File.WriteAllText(Path.Combine(Inputs, "Content/docs/first/index.md"), Markdown);
        File.WriteAllText(Path.Combine(Inputs, "Content/docs/first/diagram.svg"), "<svg xmlns=\"http://www.w3.org/2000/svg\"/>");
        File.WriteAllText(Path.Combine(Inputs, "Content/docs/next/index.md"), "# Next page\n\n## Details\n");
        File.WriteAllText(Path.Combine(Inputs, "Content/docs/navigation.json"), """
            [{"title":"Start here","pages":[
              {"file":"first/index.md","title":"First page","description":"First guide"},
              {"file":"next/index.md","title":"Next page","description":"Next guide"}]}]
            """);
    }

    [Fact]
    public async Task PublishesColocatedHtmlAndUnchangedMarkdownWithWorkingLinks()
    {
        await SitePages.WriteAsync(Output, Inputs);
        Assert.Equal(Markdown, await File.ReadAllTextAsync(Path.Combine(Output, "docs/first/index.md")));
        var html = await File.ReadAllTextAsync(Path.Combine(Output, "docs/first/index.html"));
        Assert.Contains("href=\"../next/#details\"", html);
        Assert.Contains("src=\"diagram.svg\"", html);
        Assert.Contains("&lt;Xui&gt;", html);
        Assert.Contains("href=\"../../docs/first/\" aria-current=\"page\"", html);
        Assert.Contains("href=\"../../docs/next/\"", html);
        Assert.Contains("href=\"../../home.css\"", html);
        Assert.Contains("type=\"text/markdown\"", html);
        Assert.True(File.Exists(Path.Combine(Output, "docs/first/diagram.svg")));
        Assert.Contains("url=first/", await File.ReadAllTextAsync(Path.Combine(Output, "docs/first.html")));
        Assert.Contains("url=first/", await File.ReadAllTextAsync(Path.Combine(Output, "docs/index.html")));
    }

    [Fact]
    public async Task ReusesHomepageChromeAndPreservesExistingApiOutput()
    {
        Directory.CreateDirectory(Path.Combine(Output, "api"));
        await File.WriteAllTextAsync(Path.Combine(Output, "api/index.html"), "Existing API");
        await SitePages.WriteAsync(Output, Inputs);
        var home = await File.ReadAllTextAsync(Path.Combine(Output, "index.html"));
        Assert.Contains("href=\"./docs/\"", home);
        Assert.Contains("TikTok", home);
        Assert.DoesNotContain("{{", home);
        Assert.Equal("Existing API", await File.ReadAllTextAsync(Path.Combine(Output, "api/index.html")));
    }

    [Fact]
    public async Task NestedArticlesKeepAssetsAndLegacyRedirectsRelative()
    {
        Directory.CreateDirectory(Path.Combine(Inputs, "Content/docs/topics/deep"));
        await File.WriteAllTextAsync(Path.Combine(Inputs, "Content/docs/topics/deep/index.md"), "# Nested article\n");
        await File.WriteAllTextAsync(Path.Combine(Inputs, "Content/docs/navigation.json"), """
            [{"title":"Topics","pages":[{"file":"topics/deep/index.md","title":"Deep","description":"Nested guide"}]}]
            """);
        await SitePages.WriteAsync(Output, Inputs);
        var html = await File.ReadAllTextAsync(Path.Combine(Output, "docs/topics/deep/index.html"));
        Assert.Contains("href=\"../../../home.css\"", html);
        Assert.Contains("href=\"../../../docs/topics/deep/\" aria-current=\"page\"", html);
        Assert.Contains("url=deep/", await File.ReadAllTextAsync(Path.Combine(Output, "docs/topics/deep.html")));
    }

    [Fact]
    public async Task RootLlmIndexLinksDirectlyToEveryArticleMarkdown()
    {
        await SitePages.WriteAsync(Output, Inputs);
        await LlmIndex.WriteAsync(Output);
        var index = await File.ReadAllTextAsync(Path.Combine(Output, "llms.txt"));
        Assert.Contains("[First page](docs/first/index.md)", index);
        Assert.Contains("[Next page](docs/next/index.md)", index);
        Assert.False(File.Exists(Path.Combine(Output, "docs/llms.txt")));
    }

    [Theory]
    [InlineData("missing/index.md")]
    [InlineData("../outside/index.md")]
    [InlineData("first/index.md")]
    public async Task RejectsMissingEscapingOrDuplicateNavigationEntries(string invalid)
    {
        var path = Path.Combine(Inputs, "Content/docs/navigation.json");
        await File.WriteAllTextAsync(path, (await File.ReadAllTextAsync(path)).Replace("next/index.md", invalid));
        await Assert.ThrowsAsync<InvalidDataException>(() => SitePages.WriteAsync(Output, Inputs));
    }

    [Fact]
    public async Task DocsTopicsNavigateToOverviewsAndArticlesExposeRenderedHeadingAnchors()
    {
        Directory.CreateDirectory(Path.Combine(Inputs, "Content/docs/topic"));
        const string overview = "# Drawing\n\nLearn to draw a view.\n\n## In this section\n\n[Next page](../next/index.md)\n";
        await File.WriteAllTextAsync(Path.Combine(Inputs, "Content/docs/topic/index.md"), overview);
        await File.WriteAllTextAsync(Path.Combine(Inputs, "Content/docs/next/index.md"),
            "# Next page\n\n## Details\n\n### Draw `View` & **paint**\n\n## Details\n\n```markdown\n## Not a heading\n```\n");
        await File.WriteAllTextAsync(Path.Combine(Inputs, "Content/docs/navigation.json"), """
            [{"title":"Start here","pages":[{"file":"first/index.md","title":"First page","description":"First guide"}]},
             {"title":"Drawing","category":"Graphics","file":"topic/index.md","pages":[
              {"file":"topic/index.md","title":"Drawing","description":"Learn to draw"},
              {"file":"next/index.md","title":"Next page","description":"Next guide"}]}]
            """);
        await SitePages.WriteAsync(Output, Inputs);
        var first = await File.ReadAllTextAsync(Path.Combine(Output, "docs/first/index.html"));
        Assert.Contains("<details class=\"docs-tree api-assembly\"><summary tabindex=\"-1\"><a href=\"../../docs/topic/\">Drawing</a></summary></details>", first);
        var topic = await File.ReadAllTextAsync(Path.Combine(Output, "docs/topic/index.html"));
        Assert.Contains("<details class=\"docs-tree api-assembly\" open><summary aria-current=\"page\"><span>Drawing</span>", topic);
        Assert.Contains("<details class=\"api-namespace\"><summary tabindex=\"-1\"><a href=\"../../docs/next/\">Next page</a>", topic);
        Assert.Contains("<a href=\"../next/\">Next page</a>", topic);
        Assert.Equal(overview, await File.ReadAllTextAsync(Path.Combine(Output, "docs/topic/index.md")));
        var next = await File.ReadAllTextAsync(Path.Combine(Output, "docs/next/index.html"));
        Assert.Contains("<details class=\"api-namespace\" open><summary aria-current=\"page\"><span>Next page</span>", next);
        var headings = System.Text.RegularExpressions.Regex.Matches(next, "<h[23] id=\"([^\"]+)\"")
            .Select(match => match.Groups[1].Value).ToArray();
        Assert.Equal(3, headings.Length);
        Assert.Equal(3, headings.Distinct().Count());
        foreach (var id in headings) Assert.Contains($"href=\"#{id}\"", next);
        Assert.Contains(">Draw View &amp; paint</a>", next);
        Assert.Contains("class=\"heading-level-3\"", next);
        Assert.DoesNotContain("href=\"#not-a-heading\"", next);
        await LlmIndex.WriteAsync(Output);
        Assert.Contains("[Drawing](docs/topic/index.md)", await File.ReadAllTextAsync(Path.Combine(Output, "llms.txt")));
    }

    [Fact]
    public async Task RejectsTopicOverviewOutsideItsRegisteredPages()
    {
        var path = Path.Combine(Inputs, "Content/docs/navigation.json");
        await File.WriteAllTextAsync(path, (await File.ReadAllTextAsync(path)).Replace("\"title\":\"Start here\"", "\"title\":\"Start here\",\"file\":\"unregistered/index.md\""));
        await Assert.ThrowsAsync<InvalidDataException>(() => SitePages.WriteAsync(Output, Inputs));
    }

    [Fact]
    public async Task ApiTreeOpensCurrentBranchAndLinksTypesWithinAndAcrossNamespaces()
    {
        foreach (var folder in new[] { "core", "core/first", "core/second" })
        {
            Directory.CreateDirectory(Path.Combine(Inputs, "Content/api", folder));
            await File.WriteAllTextAsync(Path.Combine(Inputs, "Content/api", folder, "index.md"), "# API\n\n[C# declarations](index.cs)\n");
        }
        await File.WriteAllTextAsync(Path.Combine(Inputs, "Content/api/navigation.json"), """
            [{"title":"Core","file":"core/index.md","pages":[
              {"file":"core/index.md","title":"Assembly overview","description":"Core"},
              {"file":"core/first/index.md","title":"First","description":"First namespace","types":[{"title":"class Node","anchor":"node"}]},
              {"file":"core/second/index.md","title":"Second","description":"Second namespace","types":[{"title":"ref struct Point","anchor":"point"}]}]}]
            """);
        await SitePages.WriteAsync(Output, Inputs);
        var html = await File.ReadAllTextAsync(Path.Combine(Output, "api/core/first/index.html"));
        Assert.Contains("<details class=\"api-assembly\" open>", html);
        Assert.Contains("<a href=\"index.cs\">C# declarations</a>", html);
        Assert.Contains("<details class=\"api-namespace\" open><summary aria-current=\"page\"><span>First</span></summary>", html);
        Assert.Contains("<details class=\"api-namespace\"><summary tabindex=\"-1\"><a href=\"../../../api/core/second/\">Second</a>", html);
        Assert.Contains("<a href=\"#node\">class Node</a>", html);
        Assert.DoesNotContain("ref struct Point", html);
        var second = await File.ReadAllTextAsync(Path.Combine(Output, "api/core/second/index.html"));
        Assert.Contains("<a href=\"#point\">ref struct Point</a>", second);
        Assert.Contains("<summary tabindex=\"-1\"><a href=\"../../../api/core/\">Core</a>", html);
        var assembly = await File.ReadAllTextAsync(Path.Combine(Output, "api/core/index.html"));
        Assert.Contains("<summary aria-current=\"page\"><span>Core</span></summary>", assembly);
    }

    private static string SourcePath([CallerFilePath] string path = "") => path;
    public void Dispose() => Directory.Delete(scratch, recursive: true);
}
