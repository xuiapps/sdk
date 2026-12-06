using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using Xui.Docs;

// Package browser-editable examples without API analysis or a DemoApp WASM build.
if (args is ["players", var playersDirectory])
{
    PlaygroundDemos.WriteAll(Path.GetFullPath(playersDirectory));
    Console.WriteLine($"Exported playground examples: {Path.GetFullPath(playersDirectory)}");
    return 0;
}

// Render authored pages into an assembled deployment without publishing WASM.
if (args is ["pages", var pagesDirectory])
{
    var destination = Path.GetFullPath(pagesDirectory);
    await ApiReference.WriteSiteAsync(destination);
    await PlaygroundSite.CopyToAsync(destination);
    await LlmIndex.WriteAsync(destination);
    Console.WriteLine($"Generated pages: {destination}");
    return 0;
}

// The publishing pipeline can index its assembled site without rebuilding WASM.
if (args is ["llms", var siteDirectory])
{
    if (!Directory.Exists(siteDirectory))
    {
        Console.Error.WriteLine($"Site directory does not exist: {siteDirectory}");
        return 1;
    }
    await LlmIndex.WriteAsync(Path.GetFullPath(siteDirectory));
    Console.WriteLine($"Generated {Path.Combine(Path.GetFullPath(siteDirectory), "llms.txt")}");
    return 0;
}

// dotnet watch sets this variable on the application process it starts.
var watching = Environment.GetEnvironmentVariable("DOTNET_WATCH") == "1";
var commands = args.Where(argument => !argument.StartsWith("--", StringComparison.Ordinal)).ToArray();
var mode = commands.Length == 0 ? (watching ? "serve" : "build") : commands[0];
if (commands.Length > 1 || mode is not ("build" or "serve") ||
    args.Any(argument => argument is not ("build" or "serve" or "--wasm" or "--aot")))
{
    Console.Error.WriteLine("Usage: dotnet run --project Xui/Docs -- [build|serve] [--wasm] [--aot]");
    Console.Error.WriteLine("       dotnet run --project Xui/Docs -- llms <site-directory>");
    Console.Error.WriteLine("       dotnet run --project Xui/Docs -- pages <site-directory>");
    Console.Error.WriteLine("       dotnet run --project Xui/Docs -- players <workspace-directory>");
    return 1;
}

// Prepare the demo before replacing the site so publish failures leave it intact.
string wasm;
try
{
    wasm = await WasmDemo.PrepareAsync(rebuild: args.Contains("--wasm"), aot: args.Contains("--aot"));
}
catch (Exception error) when (error is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}

// Keep generated output beside the executable, independent of the working directory.
var output = Path.Combine(AppContext.BaseDirectory, "site");
if (Directory.Exists(output))
    Directory.Delete(output, recursive: true);
Directory.CreateDirectory(output);
await ApiReference.WriteSiteAsync(output);
await PlaygroundSite.CopyToAsync(output);
CopyDirectory(wasm, Path.Combine(output, "wasm"));
// Keep previously published demo bookmarks working across the app rename.
foreach (var alias in new[] { "demoapp.html", "testapp.html" })
    await File.WriteAllTextAsync(Path.Combine(output, "wasm", alias),
        """<!doctype html><meta charset="utf-8"><meta http-equiv="refresh" content="0;url=./"><title>Xui DemoApp</title><a href="./">Open DemoApp</a>""");
await File.WriteAllTextAsync(Path.Combine(output, ".nojekyll"), "");
await LlmIndex.WriteAsync(output);
Console.WriteLine($"Built static site: {output}");

if (mode == "build")
    return 0;

Console.WriteLine(watching ? "Watch mode: serving the generated site." : "Serving the generated site.");
var builder = WebApplication.CreateBuilder();
builder.WebHost.UseUrls(builder.Configuration["urls"] ?? "http://localhost:5080");
await using var app = builder.Build();
using var files = new PhysicalFileProvider(output);
var contentTypes = new FileExtensionContentTypeProvider();
contentTypes.Mappings[".wasm"] = "application/wasm";
contentTypes.Mappings[".dat"] = "application/octet-stream"; // .NET globalization data
contentTypes.Mappings[".md"] = "text/markdown; charset=utf-8";
contentTypes.Mappings[".txt"] = "text/plain; charset=utf-8";
contentTypes.Mappings[".cs"] = "text/plain; charset=utf-8";
var fileServer = new FileServerOptions { FileProvider = files };
fileServer.StaticFileOptions.ContentTypeProvider = contentTypes;
// Preview assets keep their filenames between builds. Always fetch the latest copy.
fileServer.StaticFileOptions.OnPrepareResponse = context =>
    context.Context.Response.Headers.CacheControl = "no-store";
app.UseFileServer(fileServer);
await app.RunAsync();
return 0;

static void CopyDirectory(string source, string output)
{
    foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
    {
        var destination = Path.Combine(output, Path.GetRelativePath(source, file));
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        File.Copy(file, destination, overwrite: true);
    }
}
