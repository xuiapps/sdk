using Xui.Apps.DemoApp.Pages.Canvas;
using Xui.Apps.DemoApp.Pages.Canvas.Tests;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using static Xui.Apps.DemoApp.Desktop.DesktopGallery;
using NFloat = System.Runtime.InteropServices.NFloat;

namespace Xui.Apps.DemoApp.Desktop;

/// <summary>A desktop document of live Canvas samples. Mobile keeps its own carousel.</summary>
internal sealed class DesktopCanvasExample : Example, IDesktopFullPage
{
    public DesktopCanvasExample()
    {
        Title = "Canvas";
        var document = new VerticalStack { Margin = (28, 28, 40, 28) };
        document.Add(new Introduction("2D GRAPHICS", "Canvas",
            "Xui provides a C# interface for Web-standard Canvas.",
            "Explore shapes, paths, color, text and images through 22 live drawing samples."));
        document.Add(new Section("Primitive Shapes", "Start with rectangles, rounded corners and ellipses.",
            Sample<FillRectTest>("FillRect", "Rectangles", "Fill solid rectangles and layer them to build a composition."),
            Sample<EllipseTest>("Ellipse", "Ellipses", "Set the radii and rotation to draw circles and ellipses."),
            Sample<RoundRectTest>("RoundRect", "Rounded rectangles", "Use a corner radius to soften a rectangular path.")));
        document.Add(new Section("Fill & Stroke", "Control the inside of a shape and the line around it.",
            Sample<FillRuleTest>("FillRule", "Fill rules", "Compare nonzero and even-odd fills on intersecting paths."),
            Sample<LineCapJoinTest>("LineCapJoin", "Line caps & joins", "Choose how strokes end and how their corners meet."),
            Sample<DashPatternTest>("DashPattern", "Dash patterns", "Build dotted and dashed lines with repeating lengths."),
            Sample<GlobalAlphaTest>("GlobalAlpha", "Transparency", "Layer translucent shapes with a shared drawing opacity.")));
        document.Add(new Section("Paths & Curves", "Combine line segments and Bézier curves into your own geometry.",
            Sample<PathContinuationTest>("PathContinuation", "Paths", "Continue a path after drawing, or fill and stroke it together."),
            Sample<QuadraticCurveTest>("QuadraticCurve", "Quadratic curves", "Shape a curve with one control point and an endpoint."),
            Sample<CubicCurveTest>("CubicCurve", "Cubic curves", "Use two control points to guide the start and end tangents."),
            Sample<HeartCurveTest>("HeartCurve", "Closed curves", "Join curved segments into a continuous, filled silhouette."),
            Sample<StarTest>("Star", "Polygons", "Connect straight segments and close the path to create a star.")));
        document.Add(new Section("Arcs", "Draw circular segments and smooth transitions between lines.",
            Sample<ArcTest>("Arc", "Circular arcs", "Control the radius, sweep and winding direction."),
            Sample<ArcToTest>("ArcTo", "Tangent arcs", "Connect two line segments with a rounded transition."),
            Sample<ArcFlowerTest>("ArcFlower", "Repeated arcs", "Compose a radial pattern from repeated circular segments."),
            Sample<ArcToFlowerTest>("ArcToFlower", "Connected arcs", "Build a continuous outline from a series of rounded turns.")));
        document.Add(new Section("Text", "Draw typography with the same context as your shapes.",
            Sample<TextTest>("Text", "Drawing text", "Set font weight, style and alignment before drawing a string."),
            Sample<RainbowTextFillTest>("RainbowTextFill", "Gradient text", "Use a gradient as the fill for a line of text.")));
        document.Add(new Section("Images", "Bring bitmap content into your drawing.",
            Sample<DrawImageTest>("DrawImage", "Drawing images", "Place an image inside a destination rectangle."),
            Sample<BitmapFillTest>("BitmapFill", "Image patterns", "Use a repeating bitmap as the fill inside a path.")) { FillRow = false });
        document.Add(new Section("Transforms & Clipping", "Change the drawing space and control which parts are visible.",
            Sample<TransformTest>("Transform", "Transforms", "Translate, rotate and scale the canvas coordinate system."),
            Sample<ClipTest>("Clip", "Clipping", "Limit subsequent drawing to a shape or nested set of paths.")) { FillRow = false });
        Content = new ScrollView { Id = "DesktopCanvasScroll", Content = document };
    }

    private static SampleCard Sample<T>(string key, string title, string description) where T : View, new() =>
        new("CanvasCard." + key, title, description, CanvasCardDescriptions.Drawing(key).Code, new FittedDrawing(new T()));

}
