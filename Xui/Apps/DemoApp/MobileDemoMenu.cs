using Xui.Apps.DemoApp.Pages;
using Xui.Apps.DemoApp.Examples;
using Xui.Apps.DemoApp.Examples.DesignSystem;
using Xui.Apps.DemoApp.Pages.Canvas;
using Xui.Apps.DemoApp.Pages.Gestures;
using Xui.Apps.DemoApp.Pages.Grid;
using Xui.Apps.DemoApp.Pages.Layout;
using Xui.Apps.DemoApp.Pages.ThreeD;
using Xui.Core.Canvas;
using Xui.Core.UI;
using Xui.Apps.DemoApp.Pages.Testing;
using Xui.Apps.DemoApp.Pages.Layers;

namespace Xui.Apps.DemoApp;

/// <summary>Organizes the mobile DemoApp demos into touch-friendly categories.</summary>
internal sealed class MobileDemoMenu : MobileSurfaceStack
{
    public MobileDemoMenu()
    {
        AddCanvas();
        AddLayout();
        AddInput();
        AddHaptics();
        AddGpu();
        AddDesign();
        AddDeviceInfo();
        AddPerformance();
        var business = AddPanel("Line of Business");
        business.AddExample<Pages.Grove.GroveClub>("GroveClub", "Grove Club", MobileDemoIcon.Membership);
        business.AddExample<Pages.Business.ParcelDelivery>("ParcelDelivery", "Parcel Delivery", MobileDemoIcon.Cube);
        business.AddExample<Pages.Business.Reservations>("Reservations", Pages.Business.Reservations.Name, MobileDemoIcon.Dining);
        business.AddExample<Pages.Business.SmartHome>("SmartHome", "Smart Home", MobileDemoIcon.Home);
        business.AddExample<Pages.Calculator.CalculatorExample>("Calculator", "Calculator", MobileDemoIcon.Grid);

        var games = AddPanel("Games");
        games.AddExample<Pages.Circuits.CircuitsExample>("Circuits", "Circuits", MobileDemoIcon.Circuit);
        games.AddExample<Pages.Asteroids.AsteroidRun>("AsteroidRun", "Asteroid Run", MobileDemoIcon.Rocket);
        games.AddExample<Pages.Archery.ArcherRange>("ArcherRange", "Archer Range", MobileDemoIcon.Target);
        games.AddExample<Pages.Archery.ForkliftPro>("ForkliftPro", "Forklift Pro", MobileDemoIcon.Cube);
    }

    private ExampleSettings? settings;
    private readonly List<View> developerPanels = new();
    private bool developerVisible;

    protected override void OnActivate()
    {
        base.OnActivate();
        settings = GetService(typeof(ExampleSettings)) as ExampleSettings;
        if (settings is not null) settings.Changed += SyncDeveloperSections;
        SyncDeveloperSections();
    }

    protected override void OnDeactivate()
    {
        if (settings is not null) settings.Changed -= SyncDeveloperSections;
        settings = null;
        base.OnDeactivate();
    }

    private void SyncDeveloperSections()
    {
        var enabled = settings?.ShowDeveloperFeatures == true;
        if (enabled == developerVisible) return;
        developerVisible = enabled;
        foreach (var panel in developerPanels) Remove(panel);
        developerPanels.Clear();
        if (!enabled) return;
        var docs = AddPanel("Docs & Demos");
        docs.Id = "Developer.Docs";
        developerPanels.Add(docs);
        docs.AddExample<CanvasFundamentalsExample>("CanvasFundamentals", "Canvas Fundamentals", MobileDemoIcon.Drawing);
        docs.AddExample<DocsFirstAppFirstPageExample>("Docs.first-app.first-page", "Build your first page", MobileDemoIcon.Basics);
        docs.AddExample<DocsNavigationPagesExample>("Docs.navigation.pages", "Connect pages with NavigationShell", MobileDemoIcon.Basics);
        docs.AddExample<DocsLayoutFlexExample>("Docs.layout.flex", "Stacks and FlexBox", MobileDemoIcon.Basics);
        docs.AddExample<DocsLayoutGridExample>("Docs.layout.grid", "Grid layouts", MobileDemoIcon.Basics);
        docs.AddExample<DocsLayoutResponsiveExample>("Docs.layout.responsive", "Adapt to available space", MobileDemoIcon.Basics);
        docs.AddExample<DocsLayoutScrollingExample>("Docs.layout.scrolling", "Scrolling content", MobileDemoIcon.Basics);
        docs.AddExample<DocsControlsWidgetsExample>("Docs.controls.widgets", "Core views and ToolKit widgets", MobileDemoIcon.Basics);
        docs.AddExample<DocsControlsListsExample>("Docs.controls.lists", "Lists and repeated content", MobileDemoIcon.Basics);
        docs.AddExample<DocsNavigationOverlayExample>("Docs.navigation.overlay", "Overlays and additional windows", MobileDemoIcon.Basics);
        docs.AddExample<GiftBoxExample>("Docs.state.gift-box", "Gift box builder", MobileDemoIcon.Design);
        docs.AddExample<DocsPartsExample>("Docs.state.parts", "Editable parts list", MobileDemoIcon.Basics);
        docs.AddExample<DocsStateCounterExample>("Docs.state.counter", "State counter", MobileDemoIcon.Basics);
        docs.AddExample<DocsInputPointerPadExample>("Docs.input.pointer-pad", "Pointer pad", MobileDemoIcon.Basics);
        docs.AddExample<DocsInputDragPadExample>("Docs.input.drag-pad", "Drag pad", MobileDemoIcon.Basics);
        docs.AddExample<DocsInputZoomPadExample>("Docs.input.zoom-pad", "Zoom pad", MobileDemoIcon.Basics);
        docs.AddExample<DocsTextInputKeyboardPadExample>("Docs.text-input.keyboard-pad", "Keyboard pad", MobileDemoIcon.Basics);
        docs.AddExample<DocsTextInputNameFormExample>("Docs.text-input.name-form", "Name form", MobileDemoIcon.Basics);
        docs.AddExample<DocsViewsMeterExample>("Docs.views.meter", "Custom meter", MobileDemoIcon.Basics);
        docs.AddExample<DocsViewsActionToggleExample>("Docs.views.action-toggle", "Pointer and keyboard toggle", MobileDemoIcon.Basics);
        docs.AddExample<DocsViewsClippedCardExample>("Docs.views.clipped-card", "Transformed card", MobileDemoIcon.Basics);
        docs.AddExample<DocsCanvasPathsExample>("Docs.canvas.paths", "Shapes and paths", MobileDemoIcon.Basics);
        docs.AddExample<DocsCanvasPaintsExample>("Docs.canvas.paints", "Gradients and opacity", MobileDemoIcon.Basics);
        docs.AddExample<DocsCanvasTransformsExample>("Docs.canvas.transforms", "Canvas transforms", MobileDemoIcon.Basics);
        docs.AddExample<DocsCanvasTextMetricsExample>("Docs.canvas.text-metrics", "Text metrics", MobileDemoIcon.Basics);
        docs.AddExample<DocsCanvasDrawingSurfaceExample>("Docs.canvas.drawing-surface", "Interactive drawing surface", MobileDemoIcon.Basics);
        docs.AddExample<DocsAnimationTransitionExample>("Docs.animation.transition", "Finite animation", MobileDemoIcon.Basics);
        docs.AddExample<DocsGpuTriangleExample>("Docs.gpu.triangle", "Your first GPU triangle", MobileDemoIcon.Basics);
        docs.AddExample<FrameworkGuideExample>("FrameworkGuide", "Framework Guide", MobileDemoIcon.Basics);
        docs.AddExample<TextLayoutExample>("TextLayout", "Text Layout", MobileDemoIcon.TextMetrics);
        docs.AddExample<NestedStacksExample>("NestedStacks", "Nested Stacks", MobileDemoIcon.Basics);
        docs.AddExample<ViewCollectionAlignmentExample>("ViewCollectionAlignment", "Alignment", MobileDemoIcon.Flexbox);
        docs.AddExample<LayersExample>("Layers", "Layers & Overlays", MobileDemoIcon.Basics);
        var testing = AddPanel("Testing");
        testing.Id = "Developer.Testing";
        developerPanels.Add(testing);
        testing.AddExample<ScrollRowsExample>("ScrollRows", "Scroll Rows", MobileDemoIcon.Basics);
        testing.AddExample<HoverCardsExample>("HoverCards", "Hover Cards", MobileDemoIcon.Gestures);
        testing.AddExample<CanvasLoadExample>("CanvasLoad", "Canvas Load", MobileDemoIcon.Market);
    }

    private void AddCanvas()
    {
        var panel = AddPanel("Canvas");
        panel.AddExample<CanvasTestsExample>("CanvasTests", "Canvas Drawing", MobileDemoIcon.Drawing);
        panel.AddExample<CanvasAnimationsExample>("AnimatedHeart", "Canvas Animations", MobileDemoIcon.Animation);
        panel.AddExample<TextMetricsExample>("TextMetrics", "Text Metrics", MobileDemoIcon.TextMetrics);
    }

    private void AddLayout()
    {
        var panel = AddPanel("Layout");
        panel.AddExample<BasicsExample>("Basics", "Basics", MobileDemoIcon.Basics);
        panel.AddExample<GridExample>("GridLayout", "Grid Layout", MobileDemoIcon.Grid);
        panel.AddExample<FlexboxExample>("FlexboxLayout", "Flexbox Layout", MobileDemoIcon.Flexbox);
    }

    private void AddInput()
    {
        var panel = AddPanel("Input");
        panel.AddExample<GesturesExample>("Gestures", "Gestures", MobileDemoIcon.Gestures);
        panel.AddExample<TextBoxExample>("TextBox", "Text Input", MobileDemoIcon.TextInput);
    }

    private void AddHaptics()
    {
        var panel = AddPanel("Haptics & Vibration");
        panel.AddExample<HapticsExample>("Haptics", "Haptics", MobileDemoIcon.Haptics);
        panel.AddExample<LiveVibrationExample>("VibrationLive", "Live vibration", MobileDemoIcon.Vibration);
        panel.AddExample<RecordedVibrationExample>("VibrationRecord", "Record & repeat", MobileDemoIcon.Recording);
    }

    private void AddGpu()
    {
        var panel = AddPanel("GPU");
        panel.AddExample<ThreeDExample>("3D", "3D", MobileDemoIcon.Cube);
    }

    private void AddDesign()
    {
        var panel = AddPanel("Design");
        panel.AddExample<DesignSystemExample>("DesignSystem", "Design System", MobileDemoIcon.Design);
    }

    private void AddDeviceInfo()
    {
        var panel = AddPanel("Device Info");
#if IOS
        panel.AddExample<Pages.FaceScan.RawDepthExample>("RawDepth", "Raw depth point cloud", MobileDemoIcon.Cube);
        panel.AddExample<Pages.FaceMask3.FaceMaskExample>("FaceMask3", "Face Mask 3", MobileDemoIcon.Cube);
        panel.AddExample<Pages.FaceModels.FaceModelExample>("FaceModel", "Face model capture", MobileDemoIcon.Cube);
#endif
        panel.AddExample<DeviceInfoExample>("DeviceInfo", "Device Info", MobileDemoIcon.Device);
    }

    private void AddPerformance()
    {
        var panel = AddPanel("Performance");
        panel.AddExample<Pages.Market.MarketExample>("MarketPulse", "Market Pulse · 5,000 rows", MobileDemoIcon.Market);
        var floorplan = panel.AddExample<Pages.Floorplan.FloorplanExample>("OfficeFloorplan", "Office Floorplan · Vector map", MobileDemoIcon.Basics);
        floorplan.ClickMaybe += Pages.Floorplan.FloorplanDrawing.Preload;
        floorplan.ClickFarFetch += Pages.Floorplan.FloorplanDrawing.Preload;
        var gpu = panel.AddExample<Pages.FloorplanGpu.FloorplanGpuExample>("FloorplanGpu", "Floorplan GPU", MobileDemoIcon.Basics);
        gpu.ClickMaybe += Pages.FloorplanGpu.FloorplanGpuModel.Preload;
        gpu.ClickFarFetch += Pages.FloorplanGpu.FloorplanGpuModel.Preload;
        panel.AddExample<Pages.GpuGrid.GpuGridExample>("GpuGrid", "GPU spreadsheet", MobileDemoIcon.Basics);
    }

    private MobileDemoCategoryPanel AddPanel(string heading)
    {
        var panel = new MobileDemoCategoryPanel(heading)
        {
            Margin = (0, 0, 28, 0),
        };
        this.Add(panel);
        return panel;
    }
}
