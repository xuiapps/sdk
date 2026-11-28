using Xui.Apps.TestApp.Examples;
using Xui.Apps.TestApp.Examples.DesignSystem;
using Xui.Apps.TestApp.Pages.Canvas;
using Xui.Apps.TestApp.Pages.Floorplan;
using Xui.Apps.TestApp.Pages.FloorplanGpu;
using Xui.Apps.TestApp.Pages.Gestures;
using Xui.Apps.TestApp.Pages.Grid;
using Xui.Apps.TestApp.Pages.Layers;
using Xui.Apps.TestApp.Pages.Layout;
using Xui.Apps.TestApp.Pages.Market;
using Xui.Apps.TestApp.Pages.ThreeD;
using Xui.Apps.TestApp.Pages.WindowModes.MacOS;
using Xui.Core.DI;

namespace Xui.Apps.TestApp.Desktop;

internal sealed record DesktopDemo(string Id, string Title, string Group, string Description, MobileDemoIcon Icon,
    Func<Example> Create, DevicePlatform? Platform = null);

internal static class DesktopDemoCatalog
{
    public static readonly DesktopDemo[] All =
    [
        new("DesignSystem", "Design system", "SHOWCASE", "Shape a palette. Tune the controls. See every change live.", MobileDemoIcon.Design, () => new DesignSystemExample()),
        new("MarketPulse", "Market Pulse", "SHOWCASE", "5,000 simulated stocks, sparklines and interactive price histories.", MobileDemoIcon.Market, () => new MarketExample()),
        new("OfficeFloorplan", "Office floorplan", "SHOWCASE", "Explore a detailed vector map. Drag to pan and scroll to zoom.", MobileDemoIcon.Basics, () => new FloorplanExample()),
        new("FloorplanGpu", "Floorplan GPU", "SHOWCASE", "The same space, rendered with a hardware graphics pipeline.", MobileDemoIcon.Cube, () => new FloorplanGpuExample()),
        new("CanvasTests", "Canvas drawing", "RENDERING", "Paths, gradients, typography and images drawn with the 2D canvas.", MobileDemoIcon.Drawing, () => new CanvasTestsExample()),
        new("AnimatedHeart", "Motion studies", "RENDERING", "A heartbeat, a morphing shape and a little moment of completion.", MobileDemoIcon.Animation, () => new CanvasAnimationsExample()),
        new("3D", "3D rendering", "RENDERING", "A live, rotating cube rendered by the platform graphics backend.", MobileDemoIcon.Cube, () => new ThreeDExample()),
        new("TextMetrics", "Text metrics", "RENDERING", "Inspect the geometry behind glyphs, baselines and text measurement.", MobileDemoIcon.TextMetrics, () => new TextMetricsExample()),
        new("GridLayout", "Grid layout", "LAYOUT & INPUT", "Explore tracks, gaps, spanning cells and responsive arrangements.", MobileDemoIcon.Grid, () => new GridExample()),
        new("FlexboxLayout", "Flexbox", "LAYOUT & INPUT", "Direction, wrapping and alignment in flexible layouts.", MobileDemoIcon.Flexbox, () => new FlexboxExample()),
        new("Gestures", "Input playground", "LAYOUT & INPUT", "Try dragging, nested scrolling and controls that respond to your intent.", MobileDemoIcon.Gestures, () => new GesturesExample()),
        new("TextBox", "Text input", "LAYOUT & INPUT", "Native editing, selection and input filters in a simple form.", MobileDemoIcon.TextInput, () => new TextBoxExample()),
        new("Layers", "Layers & overlays", "LAYOUT & INPUT", "Borders, composed controls and overlays in the retained view tree.", MobileDemoIcon.Basics, () => new LayersExample()),
        new("TextLayout", "Text layout", "FOUNDATIONS", "Type and alignment composed with the shared layout primitives.", MobileDemoIcon.TextMetrics, () => new TextLayoutExample()),
        new("NestedStacks", "Nested stacks", "FOUNDATIONS", "Rows and columns composed into a view hierarchy.", MobileDemoIcon.Basics, () => new NestedStacksExample()),
        new("ViewCollectionAlignment", "Alignment", "FOUNDATIONS", "Inspect the alignment behavior of a collection of views.", MobileDemoIcon.Flexbox, () => new ViewCollectionAlignmentExample()),
        new("Haptics", "Haptics", "DEVICE", "Explore the feedback capabilities reported by this device.", MobileDemoIcon.Haptics, () => new HapticsExample()),
        new("VibrationLive", "Live vibration", "DEVICE", "Play a vibration pattern on devices with a supported actuator.", MobileDemoIcon.Vibration, () => new LiveVibrationExample()),
        new("VibrationRecord", "Record & repeat", "DEVICE", "Record a feedback sequence and replay it on supported devices.", MobileDemoIcon.Recording, () => new RecordedVibrationExample()),
        new("DeviceInfo", "Device information", "DEVICE", "Platform identity, display and input capabilities.", MobileDemoIcon.Device, () => new DeviceInfoExample()),
        new("WindowModes", "Window materials", "DEVICE", "Compare native title bars, transparent surfaces and acrylic windows.", MobileDemoIcon.Basics, () => new WindowModesMacOS(), DevicePlatform.MacOS),
    ];
}
