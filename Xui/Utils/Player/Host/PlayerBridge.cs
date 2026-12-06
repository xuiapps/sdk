using System.Reflection;
using System.IO.Compression;
using System.Text;
using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Xui.Core.Abstract;
using Xui.Core.Actual;
using Xui.Core.Canvas;
using Xui.Core.UI;
using Xui.Middleware.Emulator;
using Xui.Player.Compiler;
using Xui.Runtime.Browser.Actual;

namespace Xui.Player.Host;

public static partial class PlayerBridge
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static PlayerCompiler? compiler;
    private static ServiceProvider? services;
    private static Window? window;

    [JSImport("globalThis.xuiPlayerProgress")]
    private static partial void ReportProgress(string stage, int completed, int total);

    private static Task ReportCompilerProgress(CompilerProgress progress)
    {
        ReportProgress(progress.Stage, progress.Completed, progress.Total);
        // Compilation lives in a worker. Progress reaches the UI independently;
        // do not rely on browser timers to resume compiler work between batches.
        return Task.CompletedTask;
    }

    [JSExport]
    public static async Task<string> Compile(string input, string baseUrl)
    {
        if (compiler is null)
        {
            ReportProgress("references", 0, 0);
            using var http = new HttpClient { BaseAddress = new Uri(baseUrl), Timeout = TimeSpan.FromMinutes(5) };
            var manifest = JsonSerializer.Deserialize<ReferenceBundle>(await http.GetStringAsync("references/manifest.json"), Json)!;
            ReportProgress("reference-download", 0, manifest.CompressedBytes);
            var bytes = await http.GetByteArrayAsync("references/" + manifest.File);
            await ReportCompilerProgress(new("reference-unpack"));
            using var archive = new GZipStream(new MemoryStream(bytes, writable: false), CompressionMode.Decompress);
            using var reader = new BinaryReader(archive, Encoding.UTF8);
            if (Encoding.ASCII.GetString(reader.ReadBytes(8)) != "XUIREF01")
                throw new InvalidDataException("Invalid Player reference bundle. Rebuild the extension.");
            var count = reader.ReadInt32();
            if (count != manifest.Count || count is < 1 or > 1024)
                throw new InvalidDataException("Invalid Player reference count.");
            var references = new List<MetadataReference>(count);
            ReportProgress("references", 0, count);
            for (var i = 0; i < count; i++)
            {
                var nameLength = reader.ReadInt32();
                if (nameLength is < 1 or > 1024) throw new InvalidDataException("Invalid reference name.");
                var name = Encoding.UTF8.GetString(reader.ReadBytes(nameLength));
                var length = reader.ReadInt32();
                if (length is < 1 or > 64 * 1024 * 1024) throw new InvalidDataException("Invalid reference size.");
                var image = reader.ReadBytes(length);
                if (image.Length != length) throw new InvalidDataException("Truncated Player reference bundle.");
                references.Add(MetadataReference.CreateFromImage(image, filePath: name));
                if ((i + 1) % 16 == 0 || i + 1 == count)
                    await ReportCompilerProgress(new("references", i + 1, count));
            }
            compiler = new PlayerCompiler(references);
        }
        return JsonSerializer.Serialize(await compiler.CompileAsync(JsonSerializer.Deserialize<CompileRequest>(input, Json)!, ReportCompilerProgress), Json);
    }

    [JSExport]
    public static async Task<string> Run(string assembly, string entryType, string mode)
    {
        if (services is not null) throw new InvalidOperationException("Restart the Player before loading another assembly.");
        var loaded = Assembly.Load(Convert.FromBase64String(assembly));
        var type = loaded.GetType(entryType, throwOnError: true)!;
        if (!type.IsPublic || type.IsAbstract || (!typeof(View).IsAssignableFrom(type) && !typeof(Window).IsAssignableFrom(type)))
            throw new ArgumentException("The entry type must be a public, concrete Xui View or Window.");

        await BrowserPlatform.InitializeAsync("Xui Player");
        IRuntime runtime = mode == "phone"
            ? new EmulatorAppPlatform(new BrowserPlatform())
            : new WindowEmulatorPlatform(new BrowserPlatform());
        var collection = new ServiceCollection();
        collection.AddSingleton<IRuntime>(runtime);
        collection.AddSingleton<IFontSource>(Xui.Core.Fonts.Inter.Source);
        collection.AddScoped(type);
        services = collection.BuildServiceProvider();
        var entry = ActivatorUtilities.CreateInstance(services, type);
        window = entry is Window provided ? provided : new Window(services)
        {
            Content = new Xui.ToolKit.UI.Design.DesignSystemView((View)entry)
        };
        new PreviewApplication(services).Run();
        return Inspect();
    }

    [JSExport]
    public static string Inspect()
    {
        var count = 0;
        object Describe(View view, int depth)
        {
            var children = new List<object>();
            if (depth < 32 && ++count < 1000)
                for (var i = 0; i < view.Count && count < 1000; i++) children.Add(Describe(view[i], depth + 1));
            return new
            {
                type = view.GetType().FullName, id = view.Id,
                text = view is Xui.ToolKit.UI.Widgets.Button button ? button.Text : null,
                frame = new { x = (double)view.Frame.X, y = (double)view.Frame.Y, width = (double)view.Frame.Width, height = (double)view.Frame.Height },
                children
            };
        }
        return JsonSerializer.Serialize(window is null ? null : Describe(window.RootView, 0), Json);
    }

    private sealed record ReferenceBundle(string File, int Count, int CompressedBytes);

    private sealed class PreviewApplication(IServiceProvider context) : Application(context)
    {
        public override void Start() => window!.Show();
    }
}
