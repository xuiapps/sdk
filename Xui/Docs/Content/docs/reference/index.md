# Reference

Build a Xui app in C#, from your first page to responsive desktop and mobile interfaces, custom controls, Canvas drawing, and GPU rendering.

Follow these guides to build an app by hand, then explore the features your product needs. Articles include compiled examples, runnable demos where the renderer supports them, and explicit platform limits. Each page also has a Markdown version with the same explanations and expanded source code for coding assistants.

Start with [Getting Started](../getting-started/index.md), then follow App foundations to build a small app. Then follow the topics your app needs. The [API reference](../../api/index.md) provides the current public declarations alongside these guides.

## Contents

1. [App foundations](#app-foundations)
   - [Your first app](#your-first-app)
   - [Layout and adaptive interfaces](#layout-and-adaptive-interfaces)
   - [Controls and visual design](#controls-and-visual-design)
   - [State and application services](#state-and-application-services)
2. [Navigation, views, and input](#navigation-views-and-input)
   - [Pages and navigation](#pages-and-navigation)
   - [Custom views](#custom-views)
   - [Events and pointer input](#events-and-pointer-input)
   - [Keyboard and text input](#keyboard-and-text-input)
3. [Graphics and 3D](#graphics-and-3d)
   - [Canvas and 2D drawing](#canvas-and-2d-drawing)
   - [Animation](#animation)
   - [GPU and 3D drawing](#gpu-and-3d-drawing)
4. [Testing and release](#testing-and-release)
   - [Testing](#testing)
   - [Debugging and performance](#debugging-and-performance)
   - [Running and shipping](#running-and-shipping)

## App foundations

### [Your first app](../first-app/index.md)

- **[Getting Started](../getting-started/index.md)** - Install .NET and the Xui template, create an app, and run it in the emulator.
- **[Understand the generated project](../first-app/project-structure/index.md)** - Shared app sources, platform entry points, project files, assets, and the role of each package.
- **[Application, window, and view](../first-app/application-window-view/index.md)** - How an application creates a window, how a root view hosts content, and where platform runtimes fit.
- **[Build your first page](../first-app/first-page/index.md)** - Compose a logo, text, and buttons; respond to a click; update what the user sees.
- **[Run and iterate](../first-app/run-and-iterate/index.md)** - Choose a host, use the phone emulator, resize and rotate, and understand when to rebuild or restart.

### [Layout and adaptive interfaces](../layout/index.md)

- **[How layout works](../layout/how-layout-works/index.md)** - Measure and arrange, constraints, desired size, alignment, margin, and padding.
- **[Stacks and FlexBox](../layout/stacks-flexbox/index.md)** - Build rows and columns, distribute space, align children, and wrap content.
- **[Grid layouts](../layout/grid/index.md)** - Use fixed, automatic, and fractional tracks, spans, and named areas.
- **[Adapt to available space](../layout/adaptive/index.md)** - Choose width thresholds, reflow content, and share a page between a phone and a resizable desktop window.
- **[Safe areas and device geometry](../layout/safe-areas/index.md)** - Account for display scale, orientation, insets, and the on-screen keyboard.
- **[Scrolling content](../layout/scrolling/index.md)** - Size a scroll view, nest it in layouts, and handle content larger than the viewport.

### [Controls and visual design](../controls/index.md)

- **[Core views and ToolKit widgets](../controls/widgets/index.md)** - Choose between basic views and styled buttons, cards, toggles, checkboxes, and other shared widgets.
- **[Themes and design tokens](../controls/themes/index.md)** - Apply consistent colors, typography, spacing, and corner shapes; respond to preference changes.
- **[Text, fonts, and images](../controls/text-fonts-images/index.md)** - Load assets, choose fonts, measure text, and size images without distortion.
- **[Lists and repeated content](../controls/lists/index.md)** - Present collections, handle selection, and understand the current list implementation's limits for large data sets.
- **[Accessible interaction](../controls/accessible-interaction/index.md)** - Design readable text, visible focus, useful target sizes, and keyboard alternatives; document current native accessibility support and gaps.

### [State and application services](../state/index.md)

- **[State and UI updates](../state/ui-updates/index.md)** - Keep state in the right place and request layout or rendering when it changes.
- **[Build a screen with ViewController](../state/view-controllers/index.md)** - Compose service-backed views with conditional branches and keyed children.
- **[Services and dependency injection](../state/services/index.md)** - Register and resolve shared services with Xui.Core.DI and give windows and pages the dependencies they need.
- **[Async work and the UI thread](../state/async-work/index.md)** - Load data without blocking, dispatch UI changes, show progress and errors, and cancel work when a page closes.
- **[Application and window lifetime](../state/lifetime/index.md)** - Start and quit, respond to window changes, and distinguish desktop lifetime from mobile platform lifecycle behavior.
- **[Own and release resources](../state/resources/index.md)** - Dispose images and GPU resources, unsubscribe handlers, and avoid retaining pages after navigation.

## Navigation, views, and input

### [Pages and navigation](../navigation/index.md)

- **[Create a page](../navigation/create-page/index.md)** - Structure a page with content, actions, and local state using ToolKit navigation primitives.
- **[Connect pages with NavigationShell](../navigation/navigation-shell/index.md)** - Define navigation items, select a destination, and choose the initial page.
- **[Mobile navigation and back](../navigation/mobile-back/index.md)** - Move from a home page into child pages, return to the previous page, and account for platform back behavior.
- **[Desktop navigation](../navigation/desktop/index.md)** - Use a left menu to change the main content, with compact and expanded navigation at narrow widths.
- **[Page state and lifetime](../navigation/page-lifetime/index.md)** - Pass data to a destination, decide when to preserve or recreate content, and stop page work when navigating away.
- **[Overlays and additional windows](../navigation/overlays-windows/index.md)** - Choose an in-window popup or a separate desktop window; open, dismiss, and clean it up with its owner.

### [Custom views](../views/index.md)

- **[Create a View subclass](../views/create-view/index.md)** - Implement a minimal custom view and understand its layout, rendering, and input responsibilities.
- **[Measure and arrange a custom view](../views/measure-arrange/index.md)** - Respect constraints, report sizes, place children, and avoid layout feedback loops.
- **[Render and invalidate](../views/render-invalidate/index.md)** - Draw a view, request another frame when needed, and keep drawing separate from state changes.
- **[Attach, detach, and reuse](../views/lifetime/index.md)** - Manage view lifetime, inherited state, subscriptions, and resources as the view enters or leaves the tree.
- **[Build a reusable interactive control](../views/interactive-control/index.md)** - Combine layout, drawing, pointer input, keyboard access, focus, and disabled states in one control.
- **[Transforms, clipping, and layers](../views/transforms-layers/index.md)** - Position and transform content, clip drawing and input appropriately, and work with retained layers.

### [Events and pointer input](../input/index.md)

- **[Follow an event through Xui](../input/event-routing/index.md)** - Trace runtime events through the window, root view, hit testing, and view event routing; understand propagation and handling.
- **[Mouse interaction on desktop](../input/mouse/index.md)** - Handle movement, buttons, hover, and leaving a view without assuming touch has a hover state.
- **[Touch interaction on mobile](../input/touch/index.md)** - Track contact identities, phases, multiple contacts, and cancellation.
- **[Shared pointer gestures](../input/gestures/index.md)** - Build tap and drag behavior with the pointer gesture contracts, capture, and competing gesture candidates.
- **[Scrolling and trackpads](../input/scrolling/index.md)** - Handle wheel deltas and touch scrolling, nested scroll regions, and platform-specific momentum information.
- **[Zoom and coordinate conversion](../input/zoom/index.md)** - Handle magnification separately from scrolling, map input into local coordinates, and interact with transformed content.

### [Keyboard and text input](../text-input/index.md)

- **[Focus and keyboard navigation](../text-input/focus/index.md)** - Move focus, use Tab and Shift+Tab, show focus feedback, and restore focus after an overlay closes.
- **[Keys and shortcuts](../text-input/keys/index.md)** - Handle key presses and modifiers, distinguish commands from text entry, and account for platform conventions.
- **[TextBox and TextInput](../text-input/fields/index.md)** - Add editable fields, choose input options, bind app state, and show validation feedback.
- **[Editing and selection](../text-input/editing/index.md)** - Understand caret movement, selection, deletion, clipboard operations, and Unicode text boundaries.
- **[IME and soft keyboards](../text-input/ime/index.md)** - Distinguish committed text from composition, request an appropriate mobile keyboard, and keep the focused field visible; identify runtime support gaps.
- **[Custom text editors](../text-input/custom-editors/index.md)** - Implement the text-editing client contract and connect editing state, selection, rendering, and platform input.

## Graphics and 3D

### [Canvas and 2D drawing](../canvas/index.md)

- **[Canvas fundamentals](../canvas/fundamentals/index.md)** - Obtain an IContext, use Xui coordinate types, and save and restore drawing state.
- **[Shapes, paths, and curves](../canvas/shapes-paths/index.md)** - Draw rectangles, ellipses, lines, arcs, and Bezier paths with fills and strokes.
- **[Colors, gradients, and compositing](../canvas/paints/index.md)** - Apply paint, opacity, blend operations, and clipping with explicit backend support notes.
- **[Transforms and coordinate spaces](../canvas/transforms/index.md)** - Translate, scale, and rotate; combine transforms and convert between world and view coordinates.
- **[Draw and measure text](../canvas/text/index.md)** - Set fonts, use baselines and text metrics, align labels, and handle available width.
- **[Images and SVG output](../canvas/images/index.md)** - Load and draw image assets, manage their lifetime, and capture vector output through the software SVG context.
- **[Build an interactive drawing surface](../canvas/drawing-surface/index.md)** - Combine drawing, hit testing, pan, zoom, and selection in a small diagram or chart.

### [Animation](../animation/index.md)

- **[Frames and time](../animation/frames/index.md)** - Use frame callbacks and elapsed time rather than assuming a fixed refresh rate.
- **[Easing and transitions](../animation/easing/index.md)** - Animate values, interrupt or reverse a transition, and settle into a final state.
- **[Animate layout and drawing](../animation/layout-drawing/index.md)** - Choose between changing layout, transforming a view, and animating Canvas content.
- **[Animation lifetime and motion preferences](../animation/lifetime/index.md)** - Stop work for detached views, respect reduced motion where available, and avoid continuous rendering for idle content.

### [GPU and 3D drawing](../gpu/index.md)

This part of Xui is experimental. These articles state the supported backends and limitations of each example, including what happens when GPU rendering is unavailable.

- **[Choose Canvas or GPU rendering](../gpu/canvas-or-gpu/index.md)** - Understand the two rendering paths, device capabilities, resource ownership, and fallback choices.
- **[Your first GPU triangle](../gpu/triangle/index.md)** - Create buffers, a pipeline, and a render target, then submit and display a frame.
- **[Write shaders in C#](../gpu/shaders/index.md)** - Define vertex and fragment stages, pass data between them, and understand compile-time shader translation and its restrictions.
- **[Meshes, textures, and uniforms](../gpu/resources/index.md)** - Describe vertex data, upload geometry and textures, and update shader parameters.
- **[3D coordinates and cameras](../gpu/cameras/index.md)** - Work with vectors and matrices, model/view/projection transforms, perspective, and viewport sizing.
- **[Depth, culling, and lighting](../gpu/depth-and-lighting/index.md)** - Render overlapping surfaces and a lit mesh, with explicit support requirements for the example.
- **[Build an interactive 3D view](../gpu/interactive-3d/index.md)** - Display a rotating model, add mouse and touch camera controls, resize safely, and release resources when leaving the page.

## Testing and release

<span id="testing-debugging-and-performance"></span>

### [Testing](../testing/index.md)

- **[Test app logic and controls](../testing/choose-tests/index.md)** - Choose unit, component, integration, or end-to-end tests for the behavior being checked.
- **[Deterministic UI tests](../testing/deterministic/index.md)** - Use the test runtime to control time and input, navigate pages, and make assertions without a native window.
- **[Visual regression tests](../testing/visual-regressions/index.md)** - Capture SVG or raster output, use consistent fonts and device geometry, and review snapshot changes.

### [Debugging and performance](../debugging/index.md)

- **[Inspect a running app](../testing/inspect-app/index.md)** - Use DevTools and the MCP tooling to inspect views, capture screenshots, and reproduce input sequences.
- **[Debug layout and input](../testing/debug-layout-input/index.md)** - Diagnose constraints, clipping, hit testing, focus, gesture conflicts, and desktop/mobile differences.
- **[Measure performance and allocations](../testing/performance/index.md)** - Find unnecessary layouts and frames, inspect resource use, and keep hot input and drawing paths allocation-conscious.

### [Running and shipping](../shipping/index.md)

- **[Desktop apps](../shipping/desktop/index.md)** - Build and run on Windows and macOS, configure native windows, and understand distribution prerequisites.
- **[Mobile apps](../shipping/mobile/index.md)** - Set up Android and iOS tooling, run on simulators and devices, and distinguish emulator behavior from native behavior.
- **[Browser apps](../shipping/browser/index.md)** - Build WebAssembly assets, host them statically, and account for loading, browser restrictions, and deployment paths.
- **[Build release packages](../shipping/release/index.md)** - Publish the desktop, mobile, and browser builds and locate their distributable files.
- **[Platform support and fallbacks](../shipping/platform-support/index.md)** - Check the actual runtime implementation, design around unavailable features, and keep platform-specific code at the edge of the app.
- **[Troubleshooting setup and builds](../shipping/troubleshooting/index.md)** - Diagnose SDK, workload, package, native toolchain, and asset-loading problems with reproducible commands.
