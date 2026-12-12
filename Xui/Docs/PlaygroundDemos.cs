using System.Text.Json;
using Xui.Apps.DemoApp.Docs;

namespace Xui.Docs;

/// <summary>Exports the real DemoApp sources as editable browser-player workspaces.</summary>
internal static class PlaygroundDemos
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    // The browser player does not run shader generators. Do not offer a launch
    // that would fail on the generated TriangleShader members.
    internal static bool Supports(DocumentationDemo demo) => demo.Id is not ("gpu/triangle" or "state/parts" or "state/gift-box");

    internal static void WriteWorkspace(DocumentationDemo demo, string directory)
    {
        if (!Supports(demo)) throw new InvalidOperationException($"{demo.Id} requires source generation, which the browser player does not support.");
        var sourcePath = "DemoApp/Docs/" + demo.Source;
        var source = ArticleDemos.ReadSource("Xui/Apps/" + sourcePath);
        var destination = Path.Combine(directory, sourcePath);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        File.WriteAllText(destination, source);
        File.WriteAllText(Path.Combine(directory, "xui.player.json"), JsonSerializer.Serialize(new
        {
            entryType = demo.Create().GetType().FullName,
            sources = new[] { sourcePath },
            mode = "phone"
        }, Json));
        File.WriteAllText(Path.Combine(directory, "README.md"), $"""
            # {demo.Title}

            Edit [{Path.GetFileName(demo.Source)}]({sourcePath}) and save to update the preview.
            This workspace contains the original Xui DemoApp example. Each preview starts with fresh app state.

            [Source in the SDK](https://github.com/xuiapps/sdk/blob/main/Xui/Apps/{sourcePath})

            To run the same example locally:

            ```sh
            git clone https://github.com/xuiapps/sdk.git
            cd sdk
            dotnet run --project Xui/Apps/DemoApp/DemoApp.Desktop.csproj -- --demo {demo.Id}
            ```
            """);
    }

    internal static void WriteAll(string directory)
    {
        Directory.CreateDirectory(directory);
        var demos = DocumentationDemos.All.Where(Supports).ToArray();
        foreach (var demo in demos) WriteWorkspace(demo, Path.Combine(directory, demo.Id));
        File.WriteAllText(Path.Combine(directory, "index.json"), JsonSerializer.Serialize(
            demos.Select(demo => new { demo.Id, demo.Title, demo.Source }), Json));
    }

    internal static void WriteConfiguration(string output, string? url)
    {
        url ??= "./playground/";
        if (url != "./playground/" && (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")))
            throw new InvalidDataException("XUI_PLAYGROUND_URL must be an absolute HTTP or HTTPS editor URL.");
        File.WriteAllText(Path.Combine(output, "playground.json"), JsonSerializer.Serialize(new { url }, Json));
    }
}
