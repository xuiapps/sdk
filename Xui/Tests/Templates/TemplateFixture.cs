using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Xml.Linq;
using Xunit;

namespace Xui.Tests.Templates;

public sealed class TemplateFixture : IDisposable
{
    public static readonly string Root = Path.GetDirectoryName(SourcePath())!;
    public static readonly string Repository = Path.GetFullPath(Path.Combine(Root, "../../.."));
    public static readonly string Apps = Path.Combine(Root, "Apps");
    public static readonly string Artifacts = Path.Combine(Root, "Artifacts");
    public static readonly string[] Names = ["StarterCheck", "Acme.Widget", "hello-xui"];
    public static readonly string[] Targets = (Environment.GetEnvironmentVariable("XUI_TEMPLATE_TARGETS")
        ?? (OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? "Desktop,Emulator,Browser" : "Browser"))
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    private readonly FileStream testLock;
    private int command;

    public TemplateFixture()
    {
        // Never allow two runners to clean folders while another builds inside them.
        testLock = new FileStream(Path.Combine(Root, ".test.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        try
        {
            var supported = new[] { "Desktop", "Emulator", "Browser", "Android", "IOS" };
            if (Targets.Length == 0 || Targets.Any(t => !supported.Contains(t)))
                throw new ArgumentException("XUI_TEMPLATE_TARGETS must contain Desktop, Emulator, Browser, Android, or IOS.");
            if (Targets.Contains("IOS") && !OperatingSystem.IsMacOS())
                throw new InvalidOperationException("IOS requires a Mac with Xcode and the .NET iOS workload.");
            if (Targets.Any(t => t is "Desktop" or "Emulator") && !OperatingSystem.IsMacOS() && !OperatingSystem.IsWindows())
                throw new InvalidOperationException("Desktop and Emulator require macOS or Windows.");

            var suppliedFeed = Environment.GetEnvironmentVariable("XUI_TEMPLATE_PACKAGES");
            if (!string.IsNullOrEmpty(suppliedFeed))
            {
                suppliedFeed = Path.GetFullPath(suppliedFeed);
                if (!Directory.Exists(suppliedFeed)) throw new DirectoryNotFoundException(suppliedFeed);
                foreach (var owned in new[] { Apps, Artifacts })
                {
                    var relative = Path.GetRelativePath(owned, suppliedFeed);
                    if (relative == "." || (!Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar)))
                        throw new ArgumentException("Copy the supplied package feed outside Apps/ and Artifacts/ before testing; those folders are cleaned.");
                }
            }
            Clean(Apps);
            Clean(Artifacts);
            var feed = Path.Combine(Artifacts, "feed");
            Directory.CreateDirectory(feed);
            if (string.IsNullOrEmpty(suppliedFeed))
            {
                Run(Repository, "pack", "Xui.Pack.slnf", "-c", "Release", "-o", feed);
                if (Targets.Contains("Android"))
                    Run(Repository, ["pack", "Xui/Runtime/Android/Host/Android.Host.csproj", "-c", "Release", "-o", feed, .. AndroidProperties()]);
            }
            else
            {
                // Copy first: the suite owns only Apps/ and Artifacts/, never the supplied feed.
                foreach (var package in Directory.GetFiles(Path.GetFullPath(suppliedFeed), "*.nupkg"))
                    File.Copy(package, Path.Combine(feed, Path.GetFileName(package)));
            }

            var templates = Directory.GetFiles(feed, "Xui.Templates.*.nupkg");
            Assert.Single(templates);
            var hive = Path.Combine(Artifacts, "hive");
            Run(Root, "new", "install", templates[0], "--debug:custom-hive", hive);
            foreach (var name in Names)
            {
                var app = Path.Combine(Apps, name);
                Run(Root, "new", "xui", "-n", name, "-o", app, "--debug:custom-hive", hive);
                // Local feeds and a fresh cache ensure no published/stale Xui binary can mask a missing package.
                new XDocument(new XElement("configuration",
                    new XElement("packageSources", new XElement("clear"),
                        new XElement("add", new XAttribute("key", "local"), new XAttribute("value", feed)),
                        new XElement("add", new XAttribute("key", "nuget.org"), new XAttribute("value", "https://api.nuget.org/v3/index.json"))),
                    new XElement("packageSourceMapping", new XElement("clear"),
                        new XElement("packageSource", new XAttribute("key", "local"), new XElement("package", new XAttribute("pattern", "Xui.*"))),
                        new XElement("packageSource", new XAttribute("key", "nuget.org"), new XElement("package", new XAttribute("pattern", "*")))),
                    new XElement("config", new XElement("add", new XAttribute("key", "globalPackagesFolder"),
                        new XAttribute("value", Path.Combine(Artifacts, "nuget")))))).Save(Path.Combine(app, "NuGet.Config"));
            }
            File.WriteAllText(Path.Combine(Artifacts, "targets.txt"), string.Join(",", Targets));
        }
        catch { testLock.Dispose(); throw; }
    }

    public void Build(string name, string target)
    {
        var host = target is "Android" or "IOS" ? "Mobile" : target;
        var args = new List<string> { "build", $"{name}.{host}.csproj", "-c", "Release", "--verbosity", "minimal" };
        if (target == "Android")
        {
            args.AddRange(["-f", "net10.0-android", "-p:TargetFrameworks=net10.0-android"]);
            args.AddRange(AndroidProperties());
        }
        if (target == "IOS")
            // Keep the SDK's ad-hoc simulator signing; unsigned arm64 libraries
            // can compile successfully but are killed by dyld at launch.
            args.AddRange(["-f", "net10.0-ios", "-p:TargetFrameworks=net10.0-ios",
                $"-p:RuntimeIdentifier=iossimulator-{(RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "arm64" : "x64")}"]);
        Run(Path.Combine(Apps, name), args.ToArray());
    }

    private void Run(string cwd, params string[] args)
    {
        var start = new ProcessStartInfo("dotnet") { WorkingDirectory = cwd, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        start.Environment["DOTNET_NOLOGO"] = "1";
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Cannot launch dotnet.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        var log = Path.Combine(Artifacts, $"{++command:D2}-{args[0]}.log");
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(15));
        try { process.WaitForExitAsync(timeout.Token).GetAwaiter().GetResult(); }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit();
            throw new TimeoutException($"dotnet {string.Join(' ', args)} exceeded 15 minutes. See {log}.");
        }
        finally
        {
            File.WriteAllText(log, $"Directory: {cwd}\ndotnet {string.Join(' ', args)}\n\n" + stdout.GetAwaiter().GetResult() + stderr.GetAwaiter().GetResult());
        }
        var output = File.ReadAllText(log);
        Assert.True(process.ExitCode == 0, $"dotnet {args[0]} failed ({process.ExitCode}). See {log}\n" + output[^Math.Min(5000, output.Length)..]);
    }

    private static IEnumerable<string> AndroidProperties()
    {
        foreach (var (variable, property) in new[] { ("JAVA_HOME", "JavaSdkDirectory"), ("ANDROID_HOME", "AndroidSdkDirectory"), ("ANDROID_NDK_HOME", "AndroidNdkDirectory") })
            if (Environment.GetEnvironmentVariable(variable) is { Length: > 0 } value)
                yield return $"-p:{property}={value}";
    }

    private static void Clean(string path)
    {
        if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
        Directory.CreateDirectory(path);
    }
    private static string SourcePath([CallerFilePath] string path = "") => path;
    public void Dispose() => testLock.Dispose();
}
