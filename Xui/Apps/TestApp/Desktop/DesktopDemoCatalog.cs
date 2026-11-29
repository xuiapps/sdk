using Xui.Apps.TestApp.Examples;
using Xui.Apps.TestApp.Examples.DesignSystem;
using Xui.Apps.TestApp.Pages.Canvas;
using Xui.Apps.TestApp.Pages.Floorplan;
using Xui.Apps.TestApp.Pages.FloorplanGpu;
using Xui.Apps.TestApp.Pages.Layers;
using Xui.Apps.TestApp.Pages.Market;
using Xui.Apps.TestApp.Pages.ThreeD;
using Xui.Apps.TestApp.Pages.WindowModes.MacOS;
using Xui.Core.DI;

namespace Xui.Apps.TestApp.Desktop;

internal sealed record DesktopDemo(string Id, string Title, string Group, string Description, MobileDemoIcon Icon,
    Func<Example> Create, DevicePlatform? Platform = null);

internal static class DesktopDemoCatalog
{
    public const string DeveloperGroup = "DEVELOPER EXAMPLES";

    public static IEnumerable<DesktopDemo> Visible(DevicePlatform? platform, bool showDeveloperFeatures, DesktopDemoOptions options) =>
        All.Where(demo => (demo.Platform is null || demo.Platform == platform) &&
            (demo.Id != "MobileEmulator" || options.ShowMobileEmulator) &&
            (demo.Group != DeveloperGroup || showDeveloperFeatures));

    public static readonly DesktopDemo[] All =
    [
        new("CanvasTests", "Canvas", "GRAPHICS", "A C# interface for Web-standard Canvas. Explore the drawing API through live examples.", MobileDemoIcon.Drawing, () => new DesktopCanvasExample()),
        new("AnimatedHeart", "Canvas Animation", "GRAPHICS", "A heartbeat, a morphing shape and a little moment of completion.", MobileDemoIcon.Animation, () => new DesktopCanvasAnimationsExample()),
        new("TextMetrics", "Text Metrics", "GRAPHICS", "Inspect the geometry behind glyphs, baselines and text measurement.", MobileDemoIcon.TextMetrics, () => new TextMetricsExample()),
        new("Basics", "Layout Basics", "LAYOUT", "Compose text, nested stacks and aligned views with simple layout properties.", MobileDemoIcon.Basics, () => new DesktopLayoutBasicsExample()),
        new("GridLayout", "Grid Layout", "LAYOUT", "Explore tracks, gaps, spanning cells and responsive arrangements.", MobileDemoIcon.Grid, () => new DesktopGridExample()),
        new("FlexboxLayout", "Flexbox", "LAYOUT", "Direction, wrapping and alignment in flexible layouts.", MobileDemoIcon.Flexbox, () => new DesktopFlexboxExample()),
        new("Gestures", "Input Playground", "INPUT", "Draw vector paths and shapes with the mouse. Explore pointer capture, color and stroke.", MobileDemoIcon.Gestures, () => new DesktopPaintExample()),
        new("TextBox", "Text Input", "INPUT", "Native editing, selection and input filters in a simple form.", MobileDemoIcon.TextInput, () => new TextBoxExample()),
        new("3D", "3D Rendering", "3D", "A live, rotating cube rendered by the platform graphics backend.", MobileDemoIcon.Cube, () => new ThreeDExample()),
        new("DesignSystem", "Design System", "DESIGN SYSTEM", "Shape a palette. Tune the controls. See every change live.", MobileDemoIcon.Design, () => new DesignSystemExample(useDesktopSizing: true)),
        new("MobileEmulator", "Mobile Emulator", "MOBILE", "Run the mobile TestApp inside a phone. Click, drag and type to explore the same demos with touch layouts.", MobileDemoIcon.Device, () => new DesktopMobileEmulatorExample()),
        new("MarketPulse", "Market Pulse", "PERFORMANCE", "5,000 simulated stocks, sparklines and interactive price histories.", MobileDemoIcon.Market, () => new DesktopMarketExample()),
        new("OfficeFloorplan", "Office Floorplan", "PERFORMANCE", "Explore a detailed vector map. Pan with a drag or trackpad scroll; zoom with a pinch or mouse wheel.", MobileDemoIcon.Basics, () => new FloorplanExample()),
        new("FloorplanGpu", "Floorplan GPU", "PERFORMANCE", "The same space, rendered with a hardware graphics pipeline.", MobileDemoIcon.Cube, () => new FloorplanGpuExample()),
        new("TextLayout", "Text Layout", DeveloperGroup, "Type and alignment composed with the shared layout primitives.", MobileDemoIcon.TextMetrics, () => new TextLayoutExample()),
        new("NestedStacks", "Nested Stacks", DeveloperGroup, "Rows and columns composed into a view hierarchy.", MobileDemoIcon.Basics, () => new NestedStacksExample()),
        new("ViewCollectionAlignment", "Alignment", DeveloperGroup, "Inspect the alignment behavior of a collection of views.", MobileDemoIcon.Flexbox, () => new ViewCollectionAlignmentExample()),
        new("Layers", "Layers & Overlays", DeveloperGroup, "Borders, composed controls and overlays in the retained view tree.", MobileDemoIcon.Basics, () => new LayersExample()),
        new("Haptics", "Haptics", DeveloperGroup, "Explore the feedback capabilities reported by this device.", MobileDemoIcon.Haptics, () => new HapticsExample()),
        new("VibrationLive", "Live Vibration", DeveloperGroup, "Play a vibration pattern on devices with a supported actuator.", MobileDemoIcon.Vibration, () => new LiveVibrationExample()),
        new("VibrationRecord", "Record & Repeat", DeveloperGroup, "Record a feedback sequence and replay it on supported devices.", MobileDemoIcon.Recording, () => new RecordedVibrationExample()),
        new("DeviceInfo", "Device Information", DeveloperGroup, "Platform identity, display and input capabilities.", MobileDemoIcon.Device, () => new DeviceInfoExample()),
        new("WindowModes", "Window Materials", DeveloperGroup, "Compare native title bars, transparent surfaces and acrylic windows.", MobileDemoIcon.Basics, () => new WindowModesMacOS(), DevicePlatform.MacOS),
    ];
}
