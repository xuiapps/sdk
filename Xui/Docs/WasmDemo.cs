using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace Xui.Docs;

internal static class WasmDemo
{
    public static async Task<string> PrepareAsync(bool rebuild, bool aot)
    {
        var root = FindRepository();
        var project = Path.Combine(root, "Xui", "Apps", "DemoApp", "DemoApp.Browser.csproj");
        var cache = Path.Combine(root, "artifacts", "docs-wasm");
        Directory.CreateDirectory(cache);
        // A running watcher and a one-off build share DemoApp's intermediate files.
        await using var publishLock = await AcquireLockAsync(Path.Combine(cache, "publish.lock"));
        var profile = aot ? "aot" : "interpreted";
        var publish = Path.Combine(cache, profile);
        var webRoot = Path.Combine(publish, "wwwroot");
        var demoSources = Directory.GetFiles(Path.Combine(root, "Xui/Apps/DemoApp/Docs"), "*.cs", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal);
        var demoStamp = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n",
            demoSources.Select(file => Path.GetRelativePath(root, file) + "\n" + File.ReadAllText(file))))));
        var stampFile = Path.Combine(publish, ".docs-examples");

        if (!rebuild && File.Exists(Path.Combine(publish, ".complete")) &&
            File.Exists(Path.Combine(webRoot, "index.html")) &&
            File.Exists(stampFile) && await File.ReadAllTextAsync(stampFile) == demoStamp)
        {
            Console.WriteLine($"Using cached {profile} demo. Pass --wasm to republish after app changes.");
            return webRoot;
        }

        // Publish into a clean staging directory: old fingerprinted assets must not
        // survive a rebuild, and a failed publish must not replace the working cache.
        var staging = publish + ".building";
        if (Directory.Exists(staging))
            Directory.Delete(staging, recursive: true);

        Console.WriteLine($"Publishing DemoApp ({profile})...");
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            WorkingDirectory = root,
            UseShellExecute = false
        };
        foreach (var argument in new[]
        {
            "publish", project, "--configuration", "Release", "--output", staging,
            $"-p:RunAOTCompilation={aot.ToString().ToLowerInvariant()}",
            $"-p:WasmStripILAfterAOT={aot.ToString().ToLowerInvariant()}"
        })
            start.ArgumentList.Add(argument);

        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start dotnet publish.");
        await process.WaitForExitAsync();
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"DemoApp publish failed (exit code {process.ExitCode}). See the build output above.");
        if (!File.Exists(Path.Combine(staging, "wwwroot", "index.html")))
            throw new InvalidOperationException("DemoApp publish did not produce wwwroot/index.html.");

        await File.WriteAllTextAsync(Path.Combine(staging, ".complete"), "");
        await File.WriteAllTextAsync(Path.Combine(staging, ".docs-examples"), demoStamp);
        if (Directory.Exists(publish))
            Directory.Delete(publish, recursive: true);
        Directory.Move(staging, publish);
        return webRoot;
    }

    private static async Task<FileStream> AcquireLockAsync(string path)
    {
        var announced = false;
        while (true)
        {
            try
            {
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException error) when ((error.HResult & 0xffff) is 11 or 32 or 33 or 35)
            {
                if (!announced)
                    Console.WriteLine("Waiting for the other documentation demo publish to finish...");
                announced = true;
                await Task.Delay(250);
            }
        }
    }

    private static string FindRepository()
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Environment.CurrentDirectory })
            for (var directory = new DirectoryInfo(start); directory is not null; directory = directory.Parent)
                if (File.Exists(Path.Combine(directory.FullName, "Xui", "Apps", "DemoApp", "DemoApp.Browser.csproj")))
                    return directory.FullName;

        throw new DirectoryNotFoundException("Run the docs builder from the Xui checkout so it can find DemoApp.Browser.csproj.");
    }
}
