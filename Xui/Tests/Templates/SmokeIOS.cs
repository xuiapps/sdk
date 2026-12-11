#:property PublishAot=false
// Run after the IOS template builds. An optional .app path supports local host checks.
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;

if (!OperatingSystem.IsMacOS()) throw new PlatformNotSupportedException("The iOS smoke check requires macOS and Xcode.");
var root = Path.GetDirectoryName(SourcePath())!;
using var testLock = new FileStream(Path.Combine(root, ".test.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
var artifacts = Path.Combine(root, "Artifacts");
Directory.CreateDirectory(artifacts);
var app = args.Length == 1 ? Path.GetFullPath(args[0]) : Directory.GetDirectories(
    Path.Combine(root, "Apps/StarterCheck/bin"), "StarterCheck.Mobile.app", SearchOption.AllDirectories).Single();
var bundle = (await Run("/usr/libexec/PlistBuddy", "-c", "Print :CFBundleIdentifier", Path.Combine(app, "Info.plist"))).Trim();
using var runtimes = JsonDocument.Parse(await Run("xcrun", "simctl", "list", "runtimes", "--json"));
var runtime = runtimes.RootElement.GetProperty("runtimes").EnumerateArray()
    .Where(r => r.GetProperty("isAvailable").GetBoolean() && r.GetProperty("identifier").GetString()!.Contains(".iOS-") &&
        r.GetProperty("supportedDeviceTypes").EnumerateArray().Any(IsPhone))
    .OrderByDescending(r => Version.Parse(r.GetProperty("version").GetString()!))
    .ThenBy(r => r.GetProperty("identifier").GetString(), StringComparer.Ordinal).First();
// Some installed runtimes support only a specific iPhone model. Select the pair
// together rather than assuming a fixed device works with the newest runtime.
var runtimeId = runtime.GetProperty("identifier").GetString()!;
var deviceType = runtime.GetProperty("supportedDeviceTypes").EnumerateArray().First(IsPhone).GetProperty("identifier").GetString()!;
var device = (await Run("xcrun", "simctl", "create", "Xui starter CI", deviceType, runtimeId)).Trim();
try
{
    await Run("xcrun", "simctl", "boot", device);
    await Run("xcrun", "simctl", "bootstatus", device, "-b");
    await Run("xcrun", "simctl", "install", device, app);
    var launch = await Run("xcrun", "simctl", "launch", "--stdout=" + Path.Combine(artifacts, "ios-stdout.log"),
        "--stderr=" + Path.Combine(artifacts, "ios-stderr.log"), device, bundle);
    var pid = int.Parse(launch.Trim().Split(':')[^1]);
    using var process = Process.GetProcessById(pid);
    await Task.Delay(TimeSpan.FromSeconds(5));
    RequireRunning();
    await Run("xcrun", "simctl", "io", device, "screenshot", Path.Combine(artifacts, "ios-startup.png"));
    // Exercise scene resign/activate callbacks as well as cold startup.
    await Run("xcrun", "simctl", "launch", device, "com.apple.Preferences");
    await Task.Delay(TimeSpan.FromSeconds(1));
    await Run("xcrun", "simctl", "launch", device, bundle);
    await Task.Delay(TimeSpan.FromSeconds(3));
    RequireRunning();
    await Run("xcrun", "simctl", "io", device, "screenshot", Path.Combine(artifacts, "ios-resumed.png"));
    Console.WriteLine($"PASS: {bundle} starts and survives background/foreground on {runtimeId}.");

    void RequireRunning()
    {
        process.Refresh();
        if (process.HasExited) throw new InvalidOperationException($"{bundle} exited during scene startup/resume. See {artifacts}.");
    }
}
finally
{
    foreach (var action in new[] { "shutdown", "delete" })
        try { await Run("xcrun", "simctl", action, device); }
        catch (Exception error) { Console.Error.WriteLine($"Simulator cleanup: {error.Message}"); }
}

async Task<string> Run(string executable, params string[] arguments)
{
    var start = new ProcessStartInfo(executable) { RedirectStandardOutput = true, RedirectStandardError = true };
    foreach (var argument in arguments) start.ArgumentList.Add(argument);
    using var process = Process.Start(start) ?? throw new InvalidOperationException($"Cannot start {executable}.");
    var stdout = process.StandardOutput.ReadToEndAsync();
    var stderr = process.StandardError.ReadToEndAsync();
    // A freshly created simulator can spend several minutes initializing system services.
    var limit = TimeSpan.FromMinutes(arguments.Contains("bootstatus") ? 15 : 5);
    using var timeout = new CancellationTokenSource(limit);
    try { await process.WaitForExitAsync(timeout.Token); }
    catch (OperationCanceledException) when (timeout.IsCancellationRequested)
    {
        if (!process.HasExited) process.Kill(entireProcessTree: true);
        await process.WaitForExitAsync();
        throw new TimeoutException($"{executable} {string.Join(' ', arguments)} exceeded {limit}.\n{await stdout}{await stderr}");
    }
    var output = await stdout;
    var error = await stderr;
    await File.AppendAllTextAsync(Path.Combine(artifacts, "ios-smoke.log"),
        $"{executable} {string.Join(' ', arguments)}\n{output}{error}\n");
    if (process.ExitCode != 0) throw new InvalidOperationException($"{executable} exited {process.ExitCode}: {error}");
    return output;
}

static string SourcePath([CallerFilePath] string path = "") => path;
static bool IsPhone(JsonElement device) => device.GetProperty("productFamily").GetString() == "iPhone";
