using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Markdig.Renderers;
using Markdig.Renderers.Html;

namespace Xui.Docs;

internal static class SitePages
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UseAutoIdentifiers().UsePipeTables().Build();
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public static async Task WriteAsync(string output, string? inputs = null, string? apiContent = null)
    {
        inputs ??= AppContext.BaseDirectory;
        Directory.CreateDirectory(output);
        PlaygroundDemos.WriteConfiguration(output, Environment.GetEnvironmentVariable("XUI_PLAYGROUND_URL"));
        foreach (var folder in new[] { "Pages", "Assets" })
            CopyDirectory(Path.Combine(inputs, folder), output);

        var layouts = Path.Combine(inputs, "Layouts");
        var header = await File.ReadAllTextAsync(Path.Combine(layouts, "Header.html"));
        var footer = await File.ReadAllTextAsync(Path.Combine(layouts, "Footer.html"));
        var article = await File.ReadAllTextAsync(Path.Combine(layouts, "Article.html"));
        foreach (var file in Directory.EnumerateFiles(Path.Combine(inputs, "Pages"), "*.html", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(Path.Combine(inputs, "Pages"), file);
            var destination = Path.Combine(output, relative);
            var root = RootPrefix(relative);
            var pageHeader = header.Replace("{{root}}", root);
            if (relative == "index.html")
                pageHeader = pageHeader.Replace($"<a href=\"{root}\">Home</a>", $"<a href=\"{root}\" aria-current=\"page\">Home</a>");
            var html = (await File.ReadAllTextAsync(file))
                .Replace("{{header}}", pageHeader)
                .Replace("{{footer}}", footer.Replace("{{root}}", root));
            await File.WriteAllTextAsync(destination, html);
        }

        foreach (var section in Directory.GetDirectories(Path.Combine(inputs, "Content"))
            .Concat(apiContent is null ? [] : Directory.GetDirectories(apiContent)).Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileName(section);
            var groups = JsonSerializer.Deserialize<NavigationGroup[]>(
                await File.ReadAllTextAsync(Path.Combine(section, "navigation.json")), JsonOptions)
                ?? throw new InvalidDataException($"Empty navigation in {section}.");
            var pages = groups.SelectMany(group => group.Pages).ToArray();
            if (pages.Length == 0 || pages.Select(page => page.File).Distinct(StringComparer.OrdinalIgnoreCase).Count() != pages.Length)
                throw new InvalidDataException($"Navigation must contain unique articles: {section}.");
            foreach (var page in pages)
                if (!Regex.IsMatch(page.File, @"^(?:[a-z0-9][a-z0-9-]*/)*index\.md$") || !File.Exists(Path.Combine(section, page.File)))
                    throw new InvalidDataException($"Article must exist at a slug/index.md path: {page.File}.");
            foreach (var group in groups.Where(group => group.File is not null))
                if (!group.Pages.Any(page => page.File == group.File))
                    throw new InvalidDataException($"Topic overview must be registered among its pages: {group.File}.");

            // Copies authored Markdown and colocated assets unchanged. No runtime is
            // needed to read the HTML or to retrieve the exact Markdown source.
            var sectionOutput = Path.Combine(output, name);
            foreach (var file in Directory.EnumerateFiles(section, "*", SearchOption.AllDirectories))
            {
                if (Path.GetFileName(file) == "navigation.json") continue;
                var destination = Path.Combine(sectionOutput, Path.GetRelativePath(section, file));
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(file, destination, overwrite: true);
            }
            foreach (var page in pages)
            {
                var relative = $"{name}/{page.File[..^2]}html";
                var root = RootPrefix(relative);
                var markdown = await File.ReadAllTextAsync(Path.Combine(section, page.File));
                // Generated API pages link to declaration downloads, not authored snippet sources.
                var expanded = name == "api" ? markdown
                    : ArticleDemos.Expand(markdown, Path.GetDirectoryName(Path.Combine(output, relative))!, root, $"{name}/{page.File}");
                if (expanded != markdown)
                    await File.WriteAllTextAsync(Path.Combine(sectionOutput, page.File), expanded);
                var document = Markdown.Parse(expanded, Pipeline);
                // In Markdown, articles link to ../other/index.md. In HTML, the
                // same link opens ../other/. Images and fragments stay unchanged.
                foreach (var link in document.Descendants<LinkInline>())
                {
                    if (link.IsImage || string.IsNullOrEmpty(link.Url) || Uri.TryCreate(link.Url, UriKind.Absolute, out _)) continue;
                    var end = link.Url.IndexOfAny(['#', '?']);
                    var path = end < 0 ? link.Url : link.Url[..end];
                    var suffix = end < 0 ? "" : link.Url[end..];
                    if (path == "index.md") link.Url = "./" + suffix;
                    else if (path.EndsWith("/index.md", StringComparison.Ordinal)) link.Url = path[..^8] + suffix;
                    else if (path.EndsWith(".md", StringComparison.Ordinal)) link.Url = path[..^3] + ".html" + suffix;
                }
                var navigation = new StringBuilder();
                if (name == "api")
                {
                    navigation.Append($"<a class=\"api-overview\" href=\"{root}api/\"{(page.File == "index.md" ? " aria-current=\"page\"" : "")}>API Reference</a>");
                    var order = new[] { "Core", "Middleware", "Runtime", "Tests", "ToolKit" };
                    foreach (var category in groups.Where(group => group.File is not null).GroupBy(group => group.Category ?? "Assemblies")
                        .OrderBy(category => Array.IndexOf(order, category.Key) is var index && index >= 0 ? index : order.Length))
                    {
                        navigation.Append($"<section class=\"api-nav-group\"><h2>{Encode(category.Key)}</h2>");
                        foreach (var assembly in category) AppendNavigationTree(navigation, assembly, page, root + "api/");
                        navigation.Append("</section>");
                    }
                }
                else
                {
                    // Use the rendered document's IDs, including duplicate-heading suffixes.
                    // Only the current article needs heading links in the navigation tree.
                    var headings = document.Descendants<HeadingBlock>()
                        .Where(heading => heading.Level > 1 && heading.GetAttributes().Id is not null)
                        .Select(heading => new NavigationAnchor(
                            Markdown.ToPlainText(expanded.Substring(heading.Span.Start, heading.Span.Length), Pipeline).Trim(),
                            heading.GetAttributes().Id!, heading.Level)).ToArray();
                    var currentPage = page with { Types = headings };
                    foreach (var item in groups[0].Pages)
                    {
                        var current = item.File == page.File ? " aria-current=\"page\"" : "";
                        navigation.Append($"<a class=\"api-overview\" href=\"{root}{name}/{item.File[..^8]}\"{current}>{Encode(item.Title)}</a>");
                    }
                    foreach (var category in groups.Skip(1).GroupBy(group => group.Category ?? "Topics"))
                    {
                        navigation.Append($"<section class=\"api-nav-group\"><h2>{Encode(category.Key)}</h2>");
                        foreach (var group in category)
                        {
                            if (group.File is not null)
                            {
                                AppendNavigationTree(navigation, group, currentPage, root + name + "/", docs: true);
                                continue;
                            }
                            var active = group.Pages.Any(item => item.File == page.File);
                            navigation.Append($"<details class=\"docs-tree api-assembly\"{(active ? " open" : "")}><summary><span>{Encode(group.Title)}</span></summary><ul class=\"api-namespaces\">");
                            foreach (var item in group.Pages)
                            {
                                var current = item.File == page.File ? " aria-current=\"page\"" : "";
                                navigation.Append($"<li><a href=\"{root}{name}/{item.File[..^8]}\"{current}>{Encode(item.Title)}</a></li>");
                            }
                            navigation.Append("</ul></details>");
                        }
                        navigation.Append("</section>");
                    }
                }
                var html = article.Replace("{{title}}", Encode(page.Title))
                    .Replace("{{sidebar-label}}", "")
                    .Replace("{{page-class}}", name == "api" ? " api-page" : "")
                    .Replace("{{source}}", File.Exists(Path.Combine(section, page.File[..^2] + "cs")) ? "<a href=\"index.cs\">View C# ↗</a>" : "")
                    .Replace("{{description}}", Encode(page.Description))
                    .Replace("{{section}}", Encode(name == "docs" ? "Build with Xui" : "API reference"))
                    .Replace("{{root}}", root)
                    .Replace("{{header}}", header.Replace("{{root}}", root)
                        .Replace($"href=\"{root}{name}/\"", $"href=\"{root}{name}/\" aria-current=\"true\""))
                    .Replace("{{footer}}", footer.Replace("{{root}}", root))
                    .Replace("{{navigation}}", navigation.ToString())
                    .Replace("{{body}}", RenderMarkdown(document, page.Snippets));
                await File.WriteAllTextAsync(Path.Combine(output, relative), html);

                // Preserve old DocFX article URLs while using directory URLs everywhere new.
                if (page.File != "index.md")
                    await File.WriteAllTextAsync(Path.Combine(sectionOutput, page.File[..^9] + ".html"),
                        Redirect(Path.GetFileName(page.File[..^9]) + "/"));
            }
            if (!pages.Any(page => page.File == "index.md"))
                await File.WriteAllTextAsync(Path.Combine(sectionOutput, "index.html"), Redirect(pages[0].File[..^8]));
        }
    }

    private static string RenderMarkdown(MarkdownDocument document, CSharpHighlighting.Snippet[]? snippets)
    {
        using var writer = new StringWriter();
        var renderer = new HtmlRenderer(writer);
        Pipeline.Setup(renderer);
        renderer.ObjectRenderers.Insert(0, new CSharpHighlighting.Renderer(snippets));
        renderer.Render(document);
        return writer.ToString();
    }

    private static void AppendNavigationTree(StringBuilder html, NavigationGroup assembly, NavigationPage current, string prefix, bool docs = false)
    {
        var active = assembly.Pages.Any(page => page.File == current.File);
        html.Append($"<details class=\"{(docs ? "docs-tree " : "")}api-assembly\"{(active ? " open" : "")}>");
        Summary(assembly.File!, assembly.Title);
        // An unselected row navigates before expanding. Emit its descendants on
        // that destination page instead of duplicating every assembly on every page.
        if (!active) { html.Append("</details>"); return; }
        html.Append("<ul class=\"api-namespaces\">");
        foreach (var page in assembly.Pages.Where(page => page.File != assembly.File))
        {
            html.Append($"<li><details class=\"api-namespace\"{(page.File == current.File ? " open" : "")}>");
            Summary(page.File, page.Title);
            html.Append($"<ul class=\"api-types{(docs ? " docs-headings" : "")}\">");
            foreach (var type in page.File == current.File ? (docs ? current.Types : page.Types) ?? [] : [])
            {
                var href = (page.File == current.File ? "" : prefix + page.File[..^8]) + "#" + type.Anchor;
                html.Append($"<li{(docs ? $" class=\"heading-level-{type.Level}\"" : "")}><a href=\"{Encode(href)}\">{Encode(type.Title)}</a></li>");
            }
            html.Append("</ul></details></li>");
        }
        html.Append("</ul></details>");

        // The entire unselected row (including its chevron) is a navigation
        // link. Once selected, the same row is a native disclosure button.
        void Summary(string file, string title)
        {
            if (file == current.File)
                html.Append($"<summary aria-current=\"page\"><span>{Encode(title)}</span></summary>");
            else
                html.Append($"<summary tabindex=\"-1\"><a href=\"{Encode(prefix + file[..^8])}\">{Encode(title)}</a></summary>");
        }
    }

    private static string Encode(string text) => WebUtility.HtmlEncode(text);
    private static string RootPrefix(string file)
    {
        var depth = file.Count(c => c is '/' or '\\');
        return depth > 0 ? string.Concat(Enumerable.Repeat("../", depth)) : "./";
    }
    private static string Redirect(string url) => $"<!doctype html><html lang=\"en\"><meta charset=\"utf-8\"><meta http-equiv=\"refresh\" content=\"0;url={Encode(url)}\"><title>Xui documentation</title><a href=\"{Encode(url)}\">Open documentation</a></html>";
    private static void CopyDirectory(string source, string destination)
    {
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(destination, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
    }
    internal sealed record NavigationGroup(string Title, NavigationPage[] Pages, string? File = null, string? Category = null);
    internal sealed record NavigationPage(string File, string Title, string Description, NavigationAnchor[]? Types = null, CSharpHighlighting.Snippet[]? Snippets = null);
    internal sealed record NavigationAnchor(string Title, string Anchor, int Level = 2);
}
