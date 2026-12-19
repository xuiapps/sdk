using Xui.Apps.DemoApp.Examples;
using Xui.Apps.DemoApp.Examples.DesignSystem;
using Xui.Apps.DemoApp.Pages.Canvas;
using Xui.Apps.DemoApp.Pages.Floorplan;
using Xui.Apps.DemoApp.Pages.FloorplanGpu;
using Xui.Apps.DemoApp.Pages.Layers;
using Xui.Apps.DemoApp.Pages.Market;
using Xui.Apps.DemoApp.Pages.ThreeD;
using Xui.Apps.DemoApp.Pages.WindowModes.MacOS;
using Xui.Core.DI;
using Xui.Apps.DemoApp.Pages;
using Xui.Apps.DemoApp.Pages.Testing;

namespace Xui.Apps.DemoApp.Desktop;

internal sealed record DesktopDemo(string Id, string Title, string Group, string Description, MobileDemoIcon Icon,
    Func<Example> Create, DevicePlatform? Platform = null, bool NativeDesktopOnly = false);

internal static class DesktopDemoCatalog
{
    public const string DocsGroup = "DOCS & DEMOS";
    public const string TestingGroup = "TESTING";
    public static bool IsDeveloperGroup(string? group) => group is DocsGroup or TestingGroup;

    public static IEnumerable<DesktopDemo> Visible(DevicePlatform? platform, bool showDeveloperFeatures, DesktopDemoOptions options) =>
        All.Where(demo => (demo.Platform is null || demo.Platform == platform) &&
            (demo.Id != "MobileEmulator" || options.ShowMobileEmulator) &&
            (!IsDeveloperGroup(demo.Group) || showDeveloperFeatures) &&
            (!demo.NativeDesktopOnly || platform is DevicePlatform.MacOS or DevicePlatform.Windows));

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
        new("MobileEmulator", "Mobile Emulator", "MOBILE", "Run the mobile DemoApp inside a phone. Click, drag and type to explore the same demos with touch layouts.", MobileDemoIcon.Device, () => new DesktopMobileEmulatorExample()),
        new("MarketPulse", "Market Pulse", "PERFORMANCE", "5,000 simulated stocks, sparklines and interactive price histories.", MobileDemoIcon.Market, () => new DesktopMarketExample()),
        new("OfficeFloorplan", "Office Floorplan", "PERFORMANCE", "Explore a detailed vector map. Pan with a drag or trackpad scroll; zoom with a pinch or mouse wheel.", MobileDemoIcon.Basics, () => new FloorplanExample()),
        new("FloorplanGpu", "Floorplan GPU", "PERFORMANCE", "The same space, rendered with a hardware graphics pipeline.", MobileDemoIcon.Cube, () => new FloorplanGpuExample()),
        new("GpuGrid", "GPU spreadsheet", "PERFORMANCE", "Pan a virtual spreadsheet rendered from a glyph atlas.", MobileDemoIcon.Basics, () => new Pages.GpuGrid.GpuGridExample()),
        new("GroveClub", "Grove Club", "LINE OF BUSINESS", "Show your member card, earn points and redeem market rewards.", MobileDemoIcon.Membership, () => new Pages.Grove.GroveClub()),
        new("ParcelDelivery", "Parcel Delivery", "LINE OF BUSINESS", "Track a parcel and collect it from a locker.", MobileDemoIcon.Cube, () => new Pages.Business.ParcelDelivery()),
        new("Reservations", Pages.Business.Reservations.Name, "LINE OF BUSINESS", "Choose one of three hotel restaurants and reserve a table for dinner.", MobileDemoIcon.Dining, () => new Pages.Business.Reservations()),
        new("SmartHome", "Smart Home", "LINE OF BUSINESS", "Set the climate, lighting and blinds in each room.", MobileDemoIcon.Home, () => new Pages.Business.SmartHome()),
        new("Calculator", "Calculator", "LINE OF BUSINESS", "Simple and scientific calculations with a live result.", MobileDemoIcon.Grid, () => new Pages.Calculator.CalculatorExample()),
        new("Circuits", "Circuits", "GAMES", "Wire a lamp, split the current and trace a short circuit.", MobileDemoIcon.Circuit, () => new Pages.Circuits.CircuitsExample()),
        new("AsteroidRun", "Asteroid Run", "GAMES", "Outfit a courier and fly the asteroid lanes.", MobileDemoIcon.Rocket, () => new Pages.Asteroids.AsteroidRun()),
        new("ArcherRange", "Archer Range", "GAMES", "Loose arrows at the orchard targets.", MobileDemoIcon.Target, () => new Pages.Archery.ArcherRange()),
        new("ForkliftPro", "Forklift Pro", "GAMES", "Carry a loose crate up the ramp and park at receiving.", MobileDemoIcon.Cube, () => new Pages.Archery.ForkliftPro()),
        new("CanvasFundamentals", "Canvas Fundamentals", DocsGroup, "The live view used by the Canvas fundamentals article.", MobileDemoIcon.Drawing, () => new CanvasFundamentalsExample()),
        new("Docs.first-app.first-page", "Build your first page", DocsGroup, "Run the example from the developer guide.", MobileDemoIcon.Basics, () => new DocsFirstAppFirstPageExample()),
        new("Docs.navigation.pages", "Connect pages with NavigationShell", DocsGroup, "Run the example from the developer guide.", MobileDemoIcon.Basics, () => new DocsNavigationPagesExample()),
        new("Docs.layout.flex", "Stacks and FlexBox", DocsGroup, "Run the example from the developer guide.", MobileDemoIcon.Basics, () => new DocsLayoutFlexExample()),
        new("Docs.layout.grid", "Grid layouts", DocsGroup, "Run the example from the developer guide.", MobileDemoIcon.Basics, () => new DocsLayoutGridExample()),
        new("Docs.layout.responsive", "Adapt to available space", DocsGroup, "Run the example from the developer guide.", MobileDemoIcon.Basics, () => new DocsLayoutResponsiveExample()),
        new("Docs.layout.scrolling", "Scrolling content", DocsGroup, "Run the example from the developer guide.", MobileDemoIcon.Basics, () => new DocsLayoutScrollingExample()),
        new("Docs.controls.widgets", "Core views and ToolKit widgets", DocsGroup, "Run the example from the developer guide.", MobileDemoIcon.Basics, () => new DocsControlsWidgetsExample()),
        new("Docs.controls.lists", "Lists and repeated content", DocsGroup, "Run the example from the developer guide.", MobileDemoIcon.Basics, () => new DocsControlsListsExample()),
        new("Docs.navigation.overlay", "Overlays and additional windows", DocsGroup, "Run the example from the developer guide.", MobileDemoIcon.Basics, () => new DocsNavigationOverlayExample()),
        new("Docs.state.counter", "State counter", DocsGroup, "Run the example from the developer guide.", MobileDemoIcon.Basics, () => new DocsStateCounterExample()),
        new("Docs.input.pointer-pad", "Pointer pad", DocsGroup, "Run the example from the developer guide.", MobileDemoIcon.Basics, () => new DocsInputPointerPadExample()),
        new("Docs.input.drag-pad", "Drag pad", DocsGroup, "Run the example from the developer guide.", MobileDemoIcon.Basics, () => new DocsInputDragPadExample()),
        new("Docs.input.zoom-pad", "Zoom pad", DocsGroup, "Run the example from the developer guide.", MobileDemoIcon.Basics, () => new DocsInputZoomPadExample()),
        new("Docs.text-input.keyboard-pad", "Keyboard pad", DocsGroup, "Run the example from the developer guide.", MobileDemoIcon.Basics, () => new DocsTextInputKeyboardPadExample()),
        new("Docs.text-input.name-form", "Name form", DocsGroup, "Run the example from the developer guide.", MobileDemoIcon.Basics, () => new DocsTextInputNameFormExample()),
        new("Docs.views.meter", "Custom meter", DocsGroup, "Run the example from the developer guide.", MobileDemoIcon.Basics, () => new DocsViewsMeterExample()),
        new("Docs.views.action-toggle", "Pointer and keyboard toggle", DocsGroup, "Run the example from the developer guide.", MobileDemoIcon.Basics, () => new DocsViewsActionToggleExample()),
        new("Docs.views.clipped-card", "Transformed card", DocsGroup, "Run the example from the developer guide.", MobileDemoIcon.Basics, () => new DocsViewsClippedCardExample()),
        new("Docs.canvas.paths", "Shapes and paths", DocsGroup, "Run the example from the developer guide.", MobileDemoIcon.Basics, () => new DocsCanvasPathsExample()),
        new("Docs.canvas.paints", "Gradients and opacity", DocsGroup, "Run the example from the developer guide.", MobileDemoIcon.Basics, () => new DocsCanvasPaintsExample()),
        new("Docs.canvas.transforms", "Canvas transforms", DocsGroup, "Run the example from the developer guide.", MobileDemoIcon.Basics, () => new DocsCanvasTransformsExample()),
        new("Docs.canvas.text-metrics", "Text metrics", DocsGroup, "Run the example from the developer guide.", MobileDemoIcon.Basics, () => new DocsCanvasTextMetricsExample()),
        new("Docs.canvas.drawing-surface", "Interactive drawing surface", DocsGroup, "Run the example from the developer guide.", MobileDemoIcon.Basics, () => new DocsCanvasDrawingSurfaceExample()),
        new("Docs.animation.transition", "Finite animation", DocsGroup, "Run the example from the developer guide.", MobileDemoIcon.Basics, () => new DocsAnimationTransitionExample()),
        new("Docs.gpu.triangle", "Your first GPU triangle", DocsGroup, "Run the example from the developer guide.", MobileDemoIcon.Basics, () => new DocsGpuTriangleExample()),
        new("FrameworkGuide", "Framework Guide", DocsGroup, "Application, Core, runtimes, middleware, and deterministic testing.", MobileDemoIcon.Basics, () => new FrameworkGuideExample()),
        new("TextLayout", "Text Layout", DocsGroup, "Type and alignment composed with the shared layout primitives.", MobileDemoIcon.TextMetrics, () => new TextLayoutExample()),
        new("NestedStacks", "Nested Stacks", DocsGroup, "Rows and columns composed into a view hierarchy.", MobileDemoIcon.Basics, () => new NestedStacksExample()),
        new("ViewCollectionAlignment", "Alignment", DocsGroup, "Inspect the alignment behavior of a collection of views.", MobileDemoIcon.Flexbox, () => new ViewCollectionAlignmentExample()),
        new("Layers", "Layers & Overlays", DocsGroup, "Borders, composed controls and overlays in the retained view tree.", MobileDemoIcon.Basics, () => new LayersExample()),
        new("Docs.state.gift-box", "Gift box builder", DocsGroup, "Pack a gift, pair themes and discover combinations.", MobileDemoIcon.Design, () => new GiftBoxExample()),
        new("Docs.state.parts", "Editable parts list", DocsGroup, "Run the example from the developer guide.", MobileDemoIcon.Basics, () => new DocsPartsExample()),
        new("ScrollRows", "Scroll Rows", TestingGroup, "Forty rows for checking scrolling, clipping, and overscroll.", MobileDemoIcon.Basics, () => new ScrollRowsExample()),
        new("HoverCards", "Hover Cards", TestingGroup, "Pointer hover, press feedback, and reversible animation.", MobileDemoIcon.Gestures, () => new HoverCardsExample()),
        new("CanvasLoad", "Canvas Load", TestingGroup, "A continuously scrolling grid with FPS and per-frame allocation samples.", MobileDemoIcon.Market, () => new CanvasLoadExample()),
        new("Clock", "Clock", TestingGroup, "Open a separate desktop clock window. Leaving this page closes it.", MobileDemoIcon.Device, () => new ClockExample(), NativeDesktopOnly: true),
        new("Haptics", "Haptics", TestingGroup, "Explore the feedback capabilities reported by this device.", MobileDemoIcon.Haptics, () => new HapticsExample()),
        new("VibrationLive", "Live Vibration", TestingGroup, "Play a vibration pattern on devices with a supported actuator.", MobileDemoIcon.Vibration, () => new LiveVibrationExample()),
        new("VibrationRecord", "Record & Repeat", TestingGroup, "Record a feedback sequence and replay it on supported devices.", MobileDemoIcon.Recording, () => new RecordedVibrationExample()),
        new("DeviceInfo", "Device Information", TestingGroup, "Platform identity, display and input capabilities.", MobileDemoIcon.Device, () => new DeviceInfoExample()),
        new("WindowModes", "Window Materials", TestingGroup, "Compare native title bars, transparent surfaces and acrylic windows.", MobileDemoIcon.Basics, () => new WindowModesMacOS(), DevicePlatform.MacOS),
    ];
}
