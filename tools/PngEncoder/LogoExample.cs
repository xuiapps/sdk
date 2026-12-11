using System.Globalization;
using System.Xml.Linq;
using Xui.Apps.DemoApp.Pages.Floorplan;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Runtime.Software;
using Xui.Runtime.Software.Tessellate;
using NFloat = System.Runtime.InteropServices.NFloat;

// Maps the squircle logo's SVG elements onto software canvas calls.
internal static class LogoExample
{
    internal static void Render(string source, string destination, uint pixels)
    {
        var svg = XElement.Load(source);
        var ns = svg.Name.Namespace;
        var definitions = svg.Element(ns + "defs")!.Elements().ToDictionary(e => (string)e.Attribute("id")!);
        var group = svg.Element(ns + "g")!;
        var context = new SoftwareContext(pixels, pixels, pixels / (NFloat)64);
        string Reference(XAttribute attribute) => attribute.Value[5..^1];
        var clip = definitions[Reference(group.Attribute("clip-path")!)].Element(ns + "path")!;
        SvgPathReader.Parse((string)clip.Attribute("d")!).Visit(context);
        context.Clip();

        foreach (var element in group.Elements())
        {
            context.BeginPath();
            if (element.Name == ns + "circle")
            {
                var radius = (NFloat)(double)element.Attribute("r")!;
                context.Ellipse(((NFloat)(double)element.Attribute("cx")!, (NFloat)(double)element.Attribute("cy")!),
                    radius, radius, 0, 0, 2 * NFloat.Pi);
                context.SetFill(Colors.White);
                context.Fill();
                continue;
            }

            var path = SvgPathReader.Parse((string)element.Attribute("d")!);
            path.Visit(context);
            if (element.Attribute("stroke") is not null)
            {
                context.SetStroke(Colors.White);
                context.LineWidth = (NFloat)(double)element.Attribute("stroke-width")!;
                context.Stroke();
                continue;
            }
            var gradient = definitions[Reference(element.Attribute("fill")!)];
            // All gradient-filled logo paths are single polygons. SVG rotates the gradient
            // in normalized bounding-box space before the box is stretched into user space.
            var bounds = PathTesselator.Contouring.ContourPath(path, (NFloat)0.25).Single().Bounds;
            string rotation = (string)gradient.Attribute("gradientTransform")!;
            double radians = double.Parse(rotation[7..^1], CultureInfo.InvariantCulture) * Math.PI / 180;
            Vector axis = ((NFloat)Math.Cos(radians) / bounds.Width, (NFloat)Math.Sin(radians) / bounds.Height);
            Point start = (bounds.X, bounds.Y);
            var stops = gradient.Elements(ns + "stop").Select(e => new GradientStop(
                (NFloat)double.Parse(((string)e.Attribute("offset")!).TrimEnd('%'), CultureInfo.InvariantCulture) / 100,
                (Convert.ToUInt32(((string)e.Attribute("stop-color")!)[1..], 16) << 8) | 255u)).ToArray();
            context.SetFill(new LinearGradient(start, start + axis / axis.MagnitudeSquared, stops));
            context.Fill();
        }
        using var output = File.Create(destination);
        context.SavePng(output);
    }
}
