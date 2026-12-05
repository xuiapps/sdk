using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

// Runs inside MSBuild; BlankApp is the maintained source of the generated app.
public sealed class PrepareXuiTemplate : Task
{
    [Required] public string Repository { get; set; }
    [Required] public string Output { get; set; }
    [Required] public string Version { get; set; }

    public override bool Execute()
    {
        try
        {
            var repo = Path.GetFullPath(Repository);
            var app = Path.Combine(repo, "Xui/Apps/BlankApp");
            if (Directory.Exists(Output)) Directory.Delete(Output, true);
            Directory.CreateDirectory(Output);
            foreach (var file in Directory.GetFiles(app, "*.cs", SearchOption.AllDirectories))
            {
                var relative = file.Substring(app.Length + 1);
                if (relative.StartsWith("bin" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                    relative.StartsWith("obj" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
                Copy(file, relative);
            }
            foreach (var file in Directory.GetFiles(app, "*.csproj"))
                if (!file.EndsWith(".Browser.csproj")) Copy(file, Path.GetFileName(file));
            foreach (var folder in new[] { "Platforms", "Resources" })
                foreach (var file in Directory.GetFiles(Path.Combine(app, folder), "*", SearchOption.AllDirectories))
                    Copy(file, file.Substring(app.Length + 1));
            Copy(Path.Combine(app, "BlankApp.targets"), "BlankApp.targets");
            Copy(Path.Combine(app, "Xui.targets"), "Xui.targets");
            foreach (var file in Directory.GetFiles(Path.Combine(repo, "Xui/Runtime/Browser/wwwroot"), "*", SearchOption.AllDirectories))
                Copy(file, "wwwroot/" + file.Substring(Path.Combine(repo, "Xui/Runtime/Browser/wwwroot").Length + 1));
            Copy(Path.Combine(repo, "Xui/Runtime/Browser/Host/index.html"), "wwwroot/index.html");
            foreach (var file in Directory.GetFiles(Path.Combine(repo, "Xui/Core/Fonts/Inter"), "*.ttf"))
                Copy(file, "wwwroot/fonts/" + Path.GetFileName(file));
            Copy(Path.Combine(repo, "Xui/Core/Fonts/Inter/LICENSE.txt"), "wwwroot/fonts/LICENSE.txt");
            var overlay = Path.Combine(repo, "Xui/Utils/Templates/content/Starter");
            foreach (var file in Directory.GetFiles(overlay, "*", SearchOption.AllDirectories))
                Copy(file, file.Substring(overlay.Length + 1));

            var packages = new Dictionary<string, string>
            {
                ["Xui.Core.csproj"] = "Xui.Core", ["Xui.Core.DI.csproj"] = "Xui.Core.DI",
                ["Xui.Core.Fonts.csproj"] = "Xui.Core.Fonts", ["Xui.ToolKit.UI.csproj"] = "Xui.ToolKit.UI",
                ["Xui.Middleware.Emulator.csproj"] = "Xui.Middleware.Emulator",
                ["Xui.Middleware.DevTools.csproj"] = "Xui.Middleware.DevTools",
                ["MacOS.csproj"] = "Xui.Runtime.MacOS", ["Windows.csproj"] = "Xui.Runtime.Windows",
                ["Browser.csproj"] = "Xui.Runtime.Browser", ["IOS.csproj"] = "Xui.Runtime.IOS",
                ["Android.Host.csproj"] = "Xui.Runtime.Android.Host",
            };
            foreach (var name in new[] { "BlankApp.targets", "Xui.targets" })
            {
                var path = Path.Combine(Output, name);
                var doc = new XmlDocument(); doc.Load(path);
                foreach (XmlElement reference in doc.SelectNodes("//ProjectReference"))
                {
                    var package = doc.CreateElement("PackageReference");
                    package.SetAttribute("Include", packages[Path.GetFileName(reference.GetAttribute("Include"))]);
                    package.SetAttribute("Version", "$(XuiVersion)");
                    if (reference.HasAttribute("Condition")) package.SetAttribute("Condition", reference.GetAttribute("Condition"));
                    reference.ParentNode.ReplaceChild(package, reference);
                }
                if (name == "BlankApp.targets")
                {
                    doc.SelectSingleNode("/Project/PropertyGroup/RootNamespace").InnerText = "XuiStarterNamespace";
                    var version = doc.CreateElement("XuiVersion");
                    version.SetAttribute("Condition", "'$(XuiVersion)' == ''");
                    version.InnerText = Version;
                    doc.SelectSingleNode("/Project/PropertyGroup").AppendChild(version);
                }
                doc.Save(path);
            }
            return true;
        }
        catch (Exception error) { Log.LogErrorFromException(error, true); return false; }
    }

    private void Copy(string source, string relative)
    {
        var destination = Path.Combine(Output, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(destination));
        var extension = Path.GetExtension(source).ToLowerInvariant();
        if (extension == ".cs" || extension == ".csproj" || extension == ".targets" || extension == ".xml")
        {
            var text = File.ReadAllText(source).Replace("Xui.Apps.BlankApp", "BlankApp");
            // File paths use the literal project name; C# identifiers use the safe namespace.
            if (extension == ".csproj") text = text.Replace("BlankApp.targets", "XuiStarterProjectName.targets");
            // Preserve compiler branches while still allowing dotnet new name replacement.
            if (extension == ".cs") text = "//-:cnd:noEmit\n" + text;
            File.WriteAllText(destination, text);
        }
        else File.Copy(source, destination, true);
    }
}
