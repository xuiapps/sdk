using Xui.Core.Canvas;
using Xui.Runtime.Software;
using Xui.Runtime.Software.Actual;

if (args is ["--logo", var source, var logoDirectory])
{
    Directory.CreateDirectory(logoDirectory);
    foreach (uint size in new uint[] { 48, 512 })
        LogoExample.Render(source, Path.Combine(logoDirectory, $"xui-squircle-{size}.png"), size);
    return;
}

var directory = args.Length == 0 ? "." : args[0];
Directory.CreateDirectory(directory);
foreach (int scale in new[] { 1, 2 })
{
    int size = 64 * scale;
    var path = new Path2D();
    path.MoveTo((4 * scale, 32 * scale));
    path.CurveTo((4 * scale, 0), (60 * scale, 0), (60 * scale, 32 * scale));
    path.CurveTo((60 * scale, 64 * scale), (4 * scale, 64 * scale), (4 * scale, 32 * scale));
    path.ClosePath();
    path.Rect((24 * scale, 24 * scale, 16 * scale, 16 * scale));

    string prefix = Path.Combine(directory, $"curved-fill-{scale}x");
    Color paint = new(0x285ac0b0);
    using (IContext svg = new SvgDrawingContext((size, size), File.Create(prefix + ".svg")))
    {
        path.Visit(svg);
        svg.SetFill(paint);
        svg.Fill(FillRule.EvenOdd);
    }

    var bitmap = new SoftwareContext((uint)size, (uint)size);
    path.Visit(bitmap);
    bitmap.SetFill(paint);
    bitmap.Fill(FillRule.EvenOdd);
    using var output = File.Create(prefix + ".png");
    bitmap.SavePng(output);
}
