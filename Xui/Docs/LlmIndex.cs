using System.Text;

namespace Xui.Docs;

internal static class LlmIndex
{
    // Keep guides and the assembly/namespace outline catalog in one root map.
    private static readonly (string Title, string Path, string Description)[] Roots =
    [
        ("Home", "", "Framework overview and an interactive desktop and phone gallery running DemoApp in WebAssembly."),
        ("Docs", "docs/", "Guides to building applications with Xui."),
        ("API", "api/", "Reference for Xui namespaces, types, and members."),
        ("Playground", "playground/", "Edit C# examples and run Xui previews in the browser without an installed SDK."),
    ];

    public static async Task WriteAsync(string siteDirectory)
    {
        var lines = new List<string>
        {
            "# Xui",
            "",
            "> Xui is a cross-platform .NET UI framework for building desktop, mobile, and browser applications in C#.",
            "",
            "Applications share views, layout, input, and Canvas drawing APIs. Platform runtimes connect those APIs to native windows or the browser.",
            "",
            "## Website",
            "",
        };

        foreach (var root in Roots)
        {
            // Never link the root index to itself, or advertise an unbuilt section.
            var candidates = root.Path.Length == 0
                ? new[] { "index.md", "index.html" }
                : new[] { "llms.txt", "index.md", "index.html" };
            var entry = candidates.FirstOrDefault(file => File.Exists(Path.Combine(siteDirectory, root.Path, file)));
            if (entry is null) continue;
            var link = entry == "index.html" ? (root.Path.Length == 0 ? "./" : root.Path) : root.Path + entry;
            lines.Add($"- [{root.Title}]({link}): {root.Description}");
        }

        if (File.Exists(Path.Combine(siteDirectory, "sitemap.xml")))
            lines.Add("- [Sitemap](sitemap.xml): Published page URLs.");

        var docs = Path.Combine(siteDirectory, "docs");
        if (Directory.Exists(docs))
        {
            var articles = Directory.GetFiles(docs, "index.md", SearchOption.AllDirectories).Order(StringComparer.Ordinal).ToArray();
            if (articles.Length > 0) lines.AddRange(["", "## Documentation", ""]);
            foreach (var article in articles)
            {
                var title = (await File.ReadAllLinesAsync(article)).FirstOrDefault(line => line.StartsWith("# "))?[2..]
                    ?? Path.GetFileName(Path.GetDirectoryName(article));
                var relative = Path.GetRelativePath(siteDirectory, article).Replace('\\', '/');
                lines.Add($"- [{title}]({relative})");
            }
        }

        var api = Path.Combine(siteDirectory, "api");
        if (Directory.Exists(api))
        {
            lines.AddRange(["", "## API declarations", "",
                "Choose a complete assembly outline for the full API, or a smaller namespace outline beneath it for a focused task. The assembly file already contains its namespaces: you do not need to fetch both.", "",
                "All C# outlines contain public and protected declarations with XML documentation, without implementation bodies or private/internal members. They are reference outlines, not compilable application source. LoC includes XML comments and blank lines.", ""]);
            foreach (var assembly in Directory.GetDirectories(api).Order(StringComparer.Ordinal))
                if (File.Exists(Path.Combine(assembly, "index.cs")))
                {
                    var relative = Path.GetRelativePath(siteDirectory, assembly).Replace('\\', '/');
                    var title = (await File.ReadAllLinesAsync(Path.Combine(assembly, "index.md"))).First(line => line.StartsWith("# "))[2..];
                    var assemblyLines = ApiReference.LinesOfCode(await File.ReadAllTextAsync(Path.Combine(assembly, "index.cs")));
                    lines.Add($"- [{title} - complete assembly]({relative}/index.cs) - {assemblyLines} LoC. [Namespace guide]({relative}/index.md).");
                    foreach (var outline in Directory.GetFiles(assembly, "index.cs", SearchOption.AllDirectories)
                        .Where(file => Path.GetDirectoryName(file) != assembly).Order(StringComparer.Ordinal))
                    {
                        var namespaceTitle = (await File.ReadAllLinesAsync(Path.ChangeExtension(outline, ".md")))
                            .First(line => line.StartsWith("# "))[2..];
                        var namespacePath = Path.GetRelativePath(siteDirectory, outline).Replace('\\', '/');
                        var namespaceLines = ApiReference.LinesOfCode(await File.ReadAllTextAsync(outline));
                        lines.Add($"  - [{namespaceTitle} - namespace outline]({namespacePath}) - {namespaceLines} LoC.");
                    }
                }
        }

        lines.AddRange([
            "",
            "## Source",
            "",
            "- [Xui repository](https://github.com/xuiapps/sdk): Framework source, BlankApp starter, and DemoApp examples.",
            "",
        ]);
        var text = string.Join('\n', lines);
        if (text.Any(character => character > 127))
            throw new InvalidDataException("llms.txt must contain only ASCII characters. Check the indexed titles and paths.");
        await File.WriteAllTextAsync(Path.Combine(siteDirectory, "llms.txt"), text, new UTF8Encoding(false));
    }
}
