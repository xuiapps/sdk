#:sdk Microsoft.NET.Sdk.Web
#:property PublishAot=false
using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.AspNetCore.ResponseCompression;

// Run from the repository root. Keep Kestrel alive across edits and failed builds.
const string project = "Xui/Apps/DemoApp/DemoApp.Browser.csproj";
if (!File.Exists(project)) throw new FileNotFoundException("Run from the Xui SDK root.", project);
var builder = WebApplication.CreateBuilder(args);
builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
builder.Services.AddResponseCompression(o =>
    o.MimeTypes = ResponseCompressionDefaults.MimeTypes.Append("application/wasm"));
var app = builder.Build();
var types = new FileExtensionContentTypeProvider();
types.Mappings[".webmanifest"] = "application/manifest+json";
Dictionary<string, byte[]>? files = null;
string buildStatus = "Starting the development server…";

// Only SDK-fingerprinted files have immutable URLs. The boot manifest in
// dotnet.js, the HTML shell and build.txt must always come from this build.
var fingerprinted = new Regex(@"^_framework/[^/]+\.[a-z0-9]{10}\.(wasm|dat|js)\z",
    RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
app.UseResponseCompression();
app.MapGet("/{**path}", (HttpContext context, string? path) =>
{
    var snapshot = Volatile.Read(ref files);
    context.Response.Headers.CacheControl = "no-store";
    if (snapshot is null)
    {
        if (!string.IsNullOrEmpty(path) && path != "index.html")
            return Results.StatusCode(503);
        // The WASM launcher itself is unavailable during the first publish.
        return Results.Content($$"""
            <!doctype html><meta charset="utf-8">
            <meta name="viewport" content="width=device-width,initial-scale=1,viewport-fit=cover">
            <meta name="mobile-web-app-capable" content="yes">
            <meta name="apple-mobile-web-app-capable" content="yes">
            <meta name="apple-mobile-web-app-status-bar-style" content="black-translucent">
            <meta http-equiv="refresh" content="3">
            <title>Starting Xui</title>
            <style>
            body { margin:0; display:grid; place-items:center; height:100dvh; color:#292535; font:14px system-ui }
            main { width:min(320px,84%) } progress { width:100%; accent-color:#7925db }
            </style>
            <main><h2>Xui Gallery</h2><p>{{Volatile.Read(ref buildStatus)}}</p>
            <progress aria-label="Preparing Xui"></progress></main>
            """, "text/html");
    }
    if (string.IsNullOrEmpty(path)) path = "index.html";
    if (!snapshot.TryGetValue(path, out var bytes)) return Results.NotFound();
    if (fingerprinted.IsMatch(path))
        context.Response.Headers.CacheControl = "private, max-age=31536000, immutable";
    return Results.Bytes(bytes, types.TryGetContentType(path, out var mime) ? mime : "application/octet-stream");
});

using var edits = new SemaphoreSlim(1);
using var watcher = new FileSystemWatcher("Xui") { IncludeSubdirectories = true };
void Changed(string path)
{
    var parts = Path.GetRelativePath("Xui", path).Split(Path.DirectorySeparatorChar);
    if (parts.Any(p => p is "bin" or "obj" or "node_modules" or ".git") ||
        parts[0] is "Tests" or "Docs" || (parts[0] == "Apps" && parts.ElementAtOrDefault(1) != "DemoApp"))
        return;
    if (parts.Contains("Assets") || parts.Contains("wwwroot") ||
        Path.GetExtension(path) is ".cs" or ".csproj" or ".targets" or ".props" or ".ttf")
        edits.Release();
}
watcher.Changed += (_, e) => Changed(e.FullPath);
watcher.Created += (_, e) => Changed(e.FullPath);
watcher.Deleted += (_, e) => Changed(e.FullPath);
watcher.Renamed += (_, e) => { Changed(e.OldFullPath); Changed(e.FullPath); };
watcher.Error += (_, _) => edits.Release();
watcher.EnableRaisingEvents = true;

await app.StartAsync();
var stop = app.Lifetime.ApplicationStopping;
try
{
    while (true)
    {
        await edits.WaitAsync(stop);
        while (await edits.WaitAsync(400, stop)) { } // Coalesce editor saves.
        var output = Directory.CreateTempSubdirectory("xui-dev-");
        try
        {
            Volatile.Write(ref buildStatus, "Building the WebAssembly app…");
            using var build = Process.Start(new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
            {
                ArgumentList = { "publish", project, "-c", "Release", "-o", output.FullName,
                    "-p:PublishTrimmed=false", "-p:CompressionEnabled=false", "-p:BlazorEnableCompression=false" }
            })!;
            using var cancel = stop.Register(() => { if (!build.HasExited) build.Kill(entireProcessTree: true); });
            await build.WaitForExitAsync();
            if (build.ExitCode != 0)
            {
                Volatile.Write(ref buildStatus, "Build failed. Waiting for the next edit.");
                Console.Error.WriteLine("Build failed. Waiting for the next edit.");
                continue;
            }
            // Publish one complete snapshot. Requests never read partially written files.
            Volatile.Write(ref buildStatus, "Preparing app files…");
            var root = Path.Combine(output.FullName, "wwwroot");
            var next = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
                .ToDictionary(p => Path.GetRelativePath(root, p).Replace('\\', '/'), File.ReadAllBytes);
            if (!next.ContainsKey("index.html") || !next.ContainsKey("build.txt"))
                throw new IOException("Incomplete web output.");
            AddAssetPack(next);
            Volatile.Write(ref files, next);
            Console.WriteLine("Xui ready · " + System.Text.Encoding.UTF8.GetString(next["build.txt"]).Trim());
        }
        catch (IOException error)
        {
            Volatile.Write(ref buildStatus, "Could not load build output. Waiting for the next edit.");
            Console.Error.WriteLine(error.Message);
        }
        finally { output.Delete(recursive: true); }
    }
}
catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
finally { await app.StopAsync(); }

// A normal ZIP plus the compressed byte ranges, so browsers can unpack it
// directly with DecompressionStream without shipping a ZIP parser.
void AddAssetPack(Dictionary<string, byte[]> snapshot)
{
    var build = Encoding.UTF8.GetString(snapshot["build.txt"]).Trim();
    var ends = new Dictionary<string, long>();
    using var output = new MemoryStream();
    using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
    {
        foreach (var (path, data) in snapshot)
        {
            // Keep the bootstrap and update check independent of the pack.
            if (path is "index.html" or "build.txt" or "service-worker.js" or "update-worker.js"
                or "manifest.webmanifest" or "_framework/blazor.webassembly.js" or "_framework/dotnet.js"
                || path.StartsWith("icon-")) continue;
            var entry = zip.CreateEntry(path, CompressionLevel.Fastest);
            using (var stream = entry.Open()) stream.Write(data);
            ends[path] = output.Position;
        }
    }
    snapshot["app-assets.zip"] = output.ToArray();
    // CompressedLength is available only after closing the ZIP writer.
    output.Position = 0;
    using var archive = new ZipArchive(output, ZipArchiveMode.Read);
    var entries = archive.Entries.Select(entry =>
    {
        var path = entry.FullName;
        return new {
            path, offset = ends[path] - entry.CompressedLength, length = entry.CompressedLength,
            size = entry.Length, hash = Convert.ToBase64String(SHA256.HashData(snapshot[path])),
            mime = types.TryGetContentType(path, out var type) ? type : "application/octet-stream"
        };
    });
    snapshot["app-assets.json"] = JsonSerializer.SerializeToUtf8Bytes(new { build, size = output.Length, entries });
    snapshot["index.html"] = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(snapshot["index.html"])
        .Replace("<head>", "<head><meta name=\"xui-asset-pack\" content=\"app-assets.json\">"));
}
