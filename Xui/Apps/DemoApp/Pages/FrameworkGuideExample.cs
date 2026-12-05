using Xui.Apps.DemoApp.Desktop;
using Xui.Core.Canvas;
using Xui.Core.UI;

namespace Xui.Apps.DemoApp.Pages;

/// <summary>The SDK prototype's technology and architecture guide, using wrapping views.</summary>
public sealed class FrameworkGuideExample : Example
{
    public FrameworkGuideExample()
    {
        Title = "Framework Guide";
        var document = new VerticalStack { Margin = 24 };
        Section("Application", "C# applications create windows and compose a tree of views. The same app sources run against native, browser, or deterministic test runtimes.");
        Section("Core", "Core defines windows, input events, layout, and the Canvas drawing contract. Views measure, arrange, animate, and render without depending on a particular operating system.");
        Section("Runtime", "A platform runtime creates the actual windows, forwards input, and implements drawing. Windows, macOS, iOS, Android, and the browser each connect the shared contracts to their platform APIs.");
        Section("Middleware", "The emulator and developer tools sit between an application window and its runtime. They can translate input, inspect the view tree, and capture rendering.");
        Section("Testing", "The software and test runtimes drive views with deterministic input and frame timing. Component and integration tests verify behavior and compare SVG or image snapshots.");
        Content = new ScrollView { Id = "Docs.FrameworkGuide", Content = document };

        void Section(string title, string body)
        {
            document.Add(new Label { Text = title, FontFamily = "Inter", FontSize = 18, FontWeight = FontWeight.SemiBold, Margin = (16, 0, 8, 0) });
            document.Add(new DesktopGallery.Paragraph(body, 14, 22, new Color(0x5E6068FF)));
        }
    }
}
