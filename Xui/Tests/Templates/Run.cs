#:property PublishAot=false
// .NET 10 file-based app: dotnet run --file Xui/Tests/Templates/Run.cs -- --target Browser
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
{
    ["--target"] = OperatingSystem.IsMacOS() || OperatingSystem.IsWindows() ? "Desktop" : "Browser",
    ["--name"] = "StarterCheck",
    ["--url"] = "http://localhost:5082",
    ["--device"] = "",
};
if (args.Contains("--help"))
{
    Console.WriteLine("dotnet run --file Xui/Tests/Templates/Run.cs -- [--target Desktop|Emulator|Browser|Android|IOS] [--name StarterCheck|Acme.Widget|hello-xui] [--url http://localhost:5082] [--device DEVICE_ID]");
    return 0;
}
try
{
    for (var i = 0; i < args.Length; i += 2)
    {
        if (!options.ContainsKey(args[i]) || i + 1 == args.Length)
            throw new ArgumentException($"Unknown or incomplete option: {args[i]}. Use --help.");
        options[args[i]] = args[i + 1];
    }
    var target = options["--target"];
    var name = options["--name"];
    if (!new[] { "Desktop", "Emulator", "Browser", "Android", "IOS" }.Contains(target))
        throw new ArgumentException("Unknown target. Use --help.");
    if (!new[] { "StarterCheck", "Acme.Widget", "hello-xui" }.Contains(name))
        throw new ArgumentException("Unknown generated app. Use --help.");
    if (target == "IOS" && !OperatingSystem.IsMacOS()) throw new InvalidOperationException("IOS requires macOS.");
    if (target is "Desktop" or "Emulator" && !OperatingSystem.IsMacOS() && !OperatingSystem.IsWindows())
        throw new InvalidOperationException("Desktop and Emulator require macOS or Windows.");

    var root = Path.GetDirectoryName(SourcePath())!;
    // Keep tests from cleaning an app while it is running; multiple launchers may coexist.
    using var appLock = new FileStream(Path.Combine(root, ".test.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite);
    var app = Path.Combine(root, "Apps", name);
    if (!Directory.Exists(app)) throw new DirectoryNotFoundException("Run the template tests first. See README.md.");
    var host = target is "Android" or "IOS" ? "Mobile" : target;
    var project = Path.Combine(app, $"{name}.{host}.csproj");
    var command = new List<string>();
    if (target is "Desktop" or "Emulator" or "Browser")
    {
        command.AddRange(["run", "--project", project, "-c", "Release", "--no-build", "--no-restore"]);
        if (target == "Browser") command.AddRange(["--urls", options["--url"]]);
    }
    else
    {
        // Android and iOS share restore assets; restore again when switching frameworks.
        var framework = target == "Android" ? "net10.0-android" : "net10.0-ios";
        command.AddRange(["build", project, "-c", "Release", "-t:Run", "-f", framework, $"-p:TargetFrameworks={framework}"]);
        if (target == "Android")
        {
            AddEnvironmentProperty("JAVA_HOME", "JavaSdkDirectory");
            AddEnvironmentProperty("ANDROID_HOME", "AndroidSdkDirectory");
            if (options["--device"].Length > 0) command.Add($"-p:Device={options["--device"]}");
        }
        else
        {
            var arch = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "arm64" : "x64";
            command.AddRange([$"-p:RuntimeIdentifier=iossimulator-{arch}", "-p:EnableCodeSigning=false"]);
            if (options["--device"].Length > 0) command.Add($"-p:_DeviceName=:v2:udid={options["--device"]}");
        }
    }
    var start = new ProcessStartInfo("dotnet") { WorkingDirectory = app };
    foreach (var argument in command) start.ArgumentList.Add(argument);
    Console.WriteLine($"Launching {name}: {target}");
    using var process = Process.Start(start) ?? throw new InvalidOperationException("Cannot launch dotnet.");
    ConsoleCancelEventHandler cancel = (_, e) =>
    {
        e.Cancel = true;
        try { process.Kill(entireProcessTree: true); }
        catch (InvalidOperationException) { }
    };
    Console.CancelKeyPress += cancel;
    try { await process.WaitForExitAsync(); return process.ExitCode; }
    finally { Console.CancelKeyPress -= cancel; }

    void AddEnvironmentProperty(string variable, string property)
    {
        if (Environment.GetEnvironmentVariable(variable) is { Length: > 0 } value)
            command.Add($"-p:{property}={value}");
    }
}
catch (Exception error)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}

static string SourcePath([CallerFilePath] string path = "") => path;
