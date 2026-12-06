using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace Xui.Docs;

internal static class PlaygroundSite
{
    private static readonly HashSet<string> Excluded = ["bin", "obj", "node_modules", "media", "dist", ".playground", ".vscode-test-web", ".test-web"];

    internal static async Task CopyToAsync(string site)
    {
        var root = FindRepository();
        var player = Path.Combine(root, "Xui/Utils/Player");
        var output = Path.Combine(root, "artifacts/playground");
        var stamp = Path.Combine(root, "artifacts/playground.sha256");
        var fingerprint = Fingerprint(root);
        if (!File.Exists(Path.Combine(output, "index.html")) || !File.Exists(stamp) || await File.ReadAllTextAsync(stamp) != fingerprint)
        {
            Console.WriteLine("Building static Xui Playground (Code OSS, Player, and examples)...");
            await InstallAsync(Path.Combine(player, "VSCode"));
            await InstallAsync(Path.Combine(player, "Playground"));
            var examples = Path.Combine(player, "VSCode/.playground");
            if (Directory.Exists(examples)) Directory.Delete(examples, true);
            CopyDirectory(Path.Combine(player, "Example"), Path.Combine(examples, "Example"));
            PlaygroundDemos.WriteAll(Path.Combine(examples, "demos"));
            // Avoid recursively building the running Docs project (and locking
            // its executable on Windows). This process already exported examples.
            await RunAsync(Path.Combine(player, "VSCode"), "run", "build", "--", "--skip-examples");
            await RunAsync(Path.Combine(player, "Playground"), "run", "build");
            await File.WriteAllTextAsync(stamp, fingerprint);
        }
        else Console.WriteLine("Using cached static Xui Playground.");
        var destination = Path.Combine(site, "playground");
        if (Directory.Exists(destination)) Directory.Delete(destination, true);
        CopyDirectory(output, destination);
    }

    private static async Task InstallAsync(string directory)
    {
        var hash = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(Path.Combine(directory, "package-lock.json"))));
        var stamp = Path.Combine(directory, "node_modules/.xui-lock.sha256");
        if (File.Exists(stamp) && await File.ReadAllTextAsync(stamp) == hash) return;
        await RunAsync(directory, "ci");
        await File.WriteAllTextAsync(stamp, hash);
    }

    private static async Task RunAsync(string directory, params string[] arguments)
    {
        var start = new ProcessStartInfo(OperatingSystem.IsWindows() ? "cmd.exe" : "npm") { WorkingDirectory = directory, UseShellExecute = false };
        if (OperatingSystem.IsWindows())
        {
            start.ArgumentList.Add("/d"); start.ArgumentList.Add("/c"); start.ArgumentList.Add("npm");
        }
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start npm. Install Node.js 24 to build the playground.");
        await process.WaitForExitAsync();
        if (process.ExitCode != 0) throw new InvalidOperationException($"Playground build failed: npm {string.Join(' ', arguments)} ({process.ExitCode}).");
    }

    private static string Fingerprint(string root)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var directories = new[] { "Xui/Utils/Player", "Xui/Core", "Xui/ToolKit/UI", "Xui/Runtime/Browser", "Xui/Middleware/Emulator", "Xui/Apps/DemoApp/Docs" };
        var files = directories.SelectMany(directory => Inputs(Path.Combine(root, directory)))
            .Concat(new[] { "global.json", "Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props", "NuGet.Config", "nuget.config", "version.json", "LICENSE.md", "Xui/Docs/ArticleDemos.cs", "Xui/Docs/PlaygroundDemos.cs", "Xui/Docs/PlaygroundSite.cs" }
                .Select(file => Path.Combine(root, file)).Where(File.Exists));
        foreach (var file in files.Order(StringComparer.Ordinal))
        {
            hash.AppendData(Encoding.UTF8.GetBytes(Path.GetRelativePath(root, file).Replace('\\', '/')));
            hash.AppendData(SHA256.HashData(File.ReadAllBytes(file)));
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static IEnumerable<string> Inputs(string directory)
    {
        foreach (var file in Directory.EnumerateFiles(directory))
            if (!file.EndsWith(".vsix", StringComparison.Ordinal) && Path.GetFileName(file) != ".DS_Store" &&
                !(Path.GetFileName(directory) == "VSCode" && Path.GetFileName(file) is "LICENSE.md" or "THIRD-PARTY-NOTICES.txt"))
                yield return file;
        foreach (var child in Directory.EnumerateDirectories(directory))
            if (!Excluded.Contains(Path.GetFileName(child)))
                foreach (var file in Inputs(child)) yield return file;
    }

    private static string FindRepository()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "Xui.sln"))) return directory.FullName;
        throw new DirectoryNotFoundException("Build the playground from the Xui repository.");
    }

    private static void CopyDirectory(string source, string destination)
    {
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(destination, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, true);
        }
    }
}
