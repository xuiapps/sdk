using Xui.Apps.DemoApp.Pages.FaceModels;
using System.Runtime.InteropServices;
using System.Numerics;
using Xui.Runtime.Software;
using Xui.Runtime.Software.Actual;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;

namespace Xui.Tests.DemoApp.HeadFit;

internal sealed class Review : View
{
    private const int W = 1440, H = 400;
    private readonly IImage image = new SoftwareImagePipeline().CreateImage();
    private readonly Anatomy plan;
    private readonly float[] z = new float[W * H];

    private static Vector3 Project(Vector3 point, int view)
    {
        Vector3 p = Vector3.Transform(point + new Vector3(0, -8, 24), Matrix4x4.CreateRotationY(-view * 1.15f));
        return new(720 + 438 * view + p.X * 2.34f, 200 - p.Y * 2.34f, p.Z);
    }

    private Review(HeadSurface mesh, Anatomy plan)
    {
        this.plan = plan;
        var pixels = new byte[W * H * 4];

        Array.Fill(z, float.NegativeInfinity);
        for (int i = 0; i < W * H; i++)
        {
            pixels[4 * i] = 46;
            pixels[4 * i + 1] = 30;
            pixels[4 * i + 2] = 15;
            pixels[4 * i + 3] = 255;
        }
        for (int view = -1; view <= 1; view++)
        {
            var rot = Matrix4x4.CreateRotationY(-view * 1.15f);
            var vertices = new Vector3[mesh.Nodes.Length];
            var colors = new Vector3[mesh.Nodes.Length];
            foreach (int k in mesh.Active)
            {
                var node = mesh.Nodes[k];
                vertices[k] = Project(node.Point, view);
                var n = Vector3.TransformNormal(node.Normal, rot);
                float light = Math.Max(0, Vector3.Dot(n, Vector3.Normalize(new Vector3(-.6f, .8f, 1))));
                colors[k] = new Vector3(42, 63, 81) + light * new Vector3(171, 172, 164);
            }
            foreach (var (i, j, k) in mesh.Faces)
            {
                var a = vertices[i];
                var b = vertices[j];
                var c = vertices[k];
                float det = Cross(b - a, c - a);
                if (Math.Abs(det) < 1e-5f)
                    continue;
                for (int y = Math.Max(0, (int)MathF.Min(a.Y, MathF.Min(b.Y, c.Y))); y <= MathF.Max(a.Y, MathF.Max(b.Y, c.Y)) && y < H; y++)
                    for (int x = Math.Max(0, (int)MathF.Min(a.X, MathF.Min(b.X, c.X))); x <= MathF.Max(a.X, MathF.Max(b.X, c.X)) && x < W; x++)
                    {
                        var offset = new Vector3(x, y, 0) - a;
                        float u = Cross(offset, c - a) / det, v = Cross(b - a, offset) / det, w = 1 - u - v;
                        if (Math.Min(w, Math.Min(u, v)) < -1e-5f)
                            continue;
                        int id = y * W + x;
                        float depth = w * a.Z + u * b.Z + v * c.Z;
                        if (depth <= z[id])
                            continue;
                        z[id] = depth;
                        var color = w * colors[i] + u * colors[j] + v * colors[k];
                        pixels[4 * id] = (byte)color.Z;
                        pixels[4 * id + 1] = (byte)color.Y;
                        pixels[4 * id + 2] = (byte)color.X;
                    }
            }
        }
        image.LoadPixels(W, H, pixels);
        static float Cross(Vector3 a, Vector3 b) => a.X * b.Y - a.Y * b.X;
    }

    protected override Size MeasureCore(Size available, IMeasureContext context) => new(W, H + 144);

    internal static SVGDocument Document(HeadSurface mesh, Anatomy plan) => new()
    {
        Content = new Review(mesh, plan),
        Size = (W, H + 144),
        FontUris = Xui.Core.Fonts.Inter.URIs
    };

    protected override void RenderCore(IContext ctx)
    {
        ctx.SetFill(new Color(0x0F1E2EFF));
        ctx.FillRect(Frame);
        ctx.DrawImage(image, new Rect(0, 76, W, H));
        ctx.TextBaseline = TextBaseline.Middle;
        ctx.SetFont(new Font(26, "Inter", FontWeight.SemiBold));
        ctx.SetFill(Colors.White);
        ctx.FillText("Surface landmarks", (32, 38));
        ctx.SetFont(new Font(17, "Inter"));
        ctx.SetFill(new Color(0xABBDD0FF));
        ctx.FillText("Wearer’s right", (342, 38));
        ctx.FillText("Front", (694, 38));
        ctx.FillText("Wearer’s left", (1130, 38));
        (string Key, string Label, uint Color)[] layers = [
            ("VR","VR perimeter",0x25F4D6FF), ("Goggle","Swim goggles",0xFFD66AFF),
            ("Arm","Glasses arm",0xFF9CD8FF), ("Strap","Head strap",0x73B8FFFF),
            ("Audio","Audio estimate",0xC4A3FFFF), ("Ridge","Nose ridge",0xFF8559FF)];
        for (int i = 0; i < layers.Length; i++)
        {
            ctx.SetFill(new Color(layers[i].Color));
            ctx.FillRect(new(36 + 232 * i, 504, 24, 4));
            ctx.SetFill(Colors.White);
            ctx.FillText(layers[i].Label, (72 + 232 * i, 506));
        }
        for (int view = -1; view <= 1; view++)
        {
            bool Visible(Vector3 p)
            {
                int x = (int)MathF.Round(p.X), y = (int)MathF.Round(p.Y);
                return (uint)x < W && (uint)y < H && p.Z >= z[y * W + x] - 2;
            }
            foreach (var guide in plan.Paths)
            {
                var layer = layers.Single(l => guide.Name.EndsWith(l.Key, StringComparison.Ordinal));
                ctx.BeginPath();
                bool move = true;
                foreach (var h in guide.Samples)
                {
                    if (h is null || view != 0 && h.Point.X * view < -10)
                    { move = true; continue; }
                    var p = Project(h.Point, view);
                    if (!Visible(p))
                    { move = true; continue; }
                    if (move)
                        ctx.MoveTo((p.X, p.Y + 76));
                    else
                        ctx.LineTo((p.X, p.Y + 76));
                    move = false;
                }
                ctx.LineWidth = 5;
                ctx.SetStroke(new Color(0x0F1E2EFF));
                ctx.Stroke();
                ctx.LineWidth = 3;
                ctx.SetStroke(new Color(layer.Color));
                ctx.Stroke();
            }
            foreach (var (name, mark) in plan.Marks)
            {
                var p = Project(mark.Point, view);
                if (!Visible(p) || view != 0 && mark.Point.X * view < -10)
                    continue;
                bool nose = name.StartsWith("Nose", StringComparison.Ordinal);
                NFloat r = nose ? 7 : 5;
                ctx.BeginPath();
                ctx.RoundRect(new(p.X - r, p.Y + 76 - r, r * 2, r * 2), r);
                ctx.SetFill(new Color(nose ? 0xFF8559FFu : 0xFFFFFFFFu));
                ctx.Fill();
                ctx.SetStroke(new Color(0x0F1E2EFF));
                ctx.LineWidth = 2;
                ctx.Stroke();
            }
        }
    }
}
