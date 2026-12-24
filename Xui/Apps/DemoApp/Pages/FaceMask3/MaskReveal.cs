using System.Numerics;
using System.Runtime.InteropServices;
using Xui.Apps.DemoApp.Pages.FaceModels;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.ToolKit.UI.Widgets;
using static Xui.Apps.DemoApp.Pages.Layout.LayoutPreviewStyle;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>Render immutable snapshots on the UI thread, using only live pose after capture.</summary>
internal sealed class MaskReveal : Button
{
    private readonly IImage image;
    private readonly SurfaceRaster raster = new();
    private readonly float[] distances = new float[HeadSurface.Count];
    private readonly byte[] pixels = new byte[Side * Side * 4];
    private readonly float[] depth = new float[Side * Side];
    internal const int Side = 320;
    private HeadSurface? surface;
    internal Matrix4x4? Projection { get; private set; }
    private float target, extent;
    internal float Progress { get; private set; }

    internal MaskReveal(IImage image, Action next)
    {
        this.image = image;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Stretch;
        Clicked = () => { if (Progress >= 1) next(); };
    }

    protected override Size MeasureCore(Size available, IMeasureContext context) => new(320, 500);

    internal void Update(float progress, HeadSurface? snapshot)
    {
        target = Math.Max(target, progress);
        if (snapshot is null || snapshot == surface) return;
        surface = snapshot;
        extent = 0;
        foreach (int i in snapshot.Active)
        {
            float d = snapshot.EyeDistance(snapshot.Nodes[i].Point);
            distances[i] = d;
            extent = Math.Max(extent, d);
        }
        InvalidateRender();
    }

    internal void Advance(float seconds, Matrix4x4? pose)
    {
        if (pose.HasValue) Projection = pose;
        // Interpolate between completed milestones, never past the worker.
        float old = Progress;
        Progress = Math.Min(target, old + seconds * Math.Max(.10f, (target - old) * 2));
        if (old != Progress || pose.HasValue) InvalidateRender();
    }

    internal static Vector3 Project(Vector3 point, Matrix4x4? projection)
    {
        if (projection is not { } transform)
            return new(Side / 2 - point.X * 1.8f, Side / 2 - (point.Y - 8) * 1.8f, point.Z);
        var clip = Vector4.Transform(new Vector4(point, 1), transform);
        float scale = Side * .5f / Math.Max(.01f, clip.W);
        return new(Side / 2 + scale * clip.X, Side / 2 - scale * clip.Y, -1000 * clip.W);
    }

    protected override void RenderCore(IContext ctx)
    {
        var rect = MaskGuide.PreviewRect(Frame);
        var x = rect.Center.X;
        ctx.SetFill(Colors.White); ctx.FillRect(Frame);
        ctx.Save();
        FaceGuide.Squircle(ctx, rect); ctx.Clip();
        ctx.SetFill(new Color(0x0F1E2EFF)); ctx.FillRect(rect);
        if (surface is not null)
        {
            Array.Fill(depth, float.NegativeInfinity);
            MemoryMarshal.Cast<byte, uint>(pixels.AsSpan()).Fill(0xFF0F1E2Eu);
            // Spend most of the sweep on the central face, then reach the ears.
            float frontier = 100 * Progress + Math.Max(0, extent + 8 - 100) * MathF.Pow(Progress, 6);
            raster.Draw(surface, Matrix4x4.Identity, p => Project(p, Projection), Side, Side, pixels, depth,
                Progress < 1 ? distances : null, frontier);
            image.LoadPixels(Side, Side, pixels);
            ctx.DrawImage(image, rect);
        }
        ctx.Restore();

        bool ready = Progress >= 1;
        var center = new Point(x, (rect.Bottom + Frame.Bottom) / 2 - (ready ? 42 : 30));
        ctx.TextBaseline = TextBaseline.Middle;
        ctx.TextAlign = TextAlign.Center;
        ctx.LineWidth = 2;
        ctx.BeginPath(); ctx.Arc(center, 35, 0, MathF.Tau);
        ctx.SetStroke(PaleBlue); ctx.Stroke();
        ctx.SetStroke(ready ? Teal : Blue);
        if (Progress > 0)
        {
            ctx.BeginPath(); ctx.Arc(center, 35, -MathF.PI / 2, MathF.Tau * Progress - MathF.PI / 2);
            ctx.Stroke();
        }
        if (ready)
        {
            ctx.BeginPath(); ctx.MoveTo(new(x - 13, center.Y)); ctx.LineTo(new(x - 4, center.Y + 9));
            ctx.LineTo(new(x + 14, center.Y - 10)); ctx.LineWidth = 3; ctx.Stroke();
        }
        else
        {
            ctx.SetFont(new Font(15, "Inter", FontWeight.SemiBold));
            ctx.SetFill(Blue); ctx.FillText($"{(int)(Progress * 100)}%", center);
        }
        ctx.SetFont(new Font(19, "Inter", FontWeight.SemiBold));
        ctx.SetFill(Ink); ctx.FillText(ready ? "Face captured" : "Building your 3D scan", new(x, center.Y + 57));
        ctx.SetFont(new Font(15, "Inter", FontWeight.SemiBold));
        if (ready)
        {
            ctx.BeginPath(); ctx.RoundRect(new(x - 86, center.Y + 76, 172, 44), 22);
            ctx.SetFill(Blue); ctx.Fill();
            ctx.SetFill(Colors.White); ctx.FillText("Next", new(x, center.Y + 98));
        }
        else
        {
            ctx.SetFill(Muted);
            ctx.FillText(surface is null ? "Aligning the first frames" : "Turn gently to see the surface", new(x, center.Y + 86));
        }
    }
}
