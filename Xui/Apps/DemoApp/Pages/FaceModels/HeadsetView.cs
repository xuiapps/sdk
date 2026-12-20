using System.Numerics;
using System.Runtime.InteropServices;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Core.UI.Input;

namespace Xui.Apps.DemoApp.Pages.FaceModels;

internal enum HeadsetMode { Assembled, Housing, Section }

/// <summary>Render the actual STL triangles. Drag to turn, or slice the assembly through one eye.</summary>
internal sealed class HeadsetView(IImage image, HeadsetDesign design) : View
{
    private NFloat yaw = -.52f, pitch = -.33f;
    private int pointer = -1;
    private Point last;
    private int width, height;
    private uint[] pixels = [];
    private float[] depth = [];
    private HeadsetMode mode;

    internal void Show(HeadsetMode next)
    {
        mode = next;
        width = 0;
        InvalidateRender();
    }

    protected override Size MeasureCore(Size available, IMeasureContext context) => new(320, 300);

    public override void OnPointerEvent(ref PointerEventRef e, EventPhase phase)
    {
        if (phase != EventPhase.Bubble || mode == HeadsetMode.Section)
            return;
        if (e.Type == PointerEventType.Down && pointer < 0)
        {
            pointer = e.PointerId;
            last = e.State.Position;
            CapturePointer(pointer, PointerGestures.Drag);
        }
        else if (e.PointerId == pointer && e.Type == PointerEventType.Move)
        {
            var delta = e.State.Position - last;
            yaw += delta.X / 80;
            pitch = NFloat.Clamp(pitch + delta.Y / 80, -1.55f, 1.55f);
            last = e.State.Position;
            width = 0;
            InvalidateRender();
        }
        else if (e.PointerId == pointer && e.Type is PointerEventType.Up or PointerEventType.Cancel or PointerEventType.LostCapture)
        {
            if (e.Type != PointerEventType.LostCapture)
                ReleasePointer(pointer);
            pointer = -1;
        }
    }

    protected override void RenderCore(IContext ctx)
    {
        int w = (int)NFloat.Ceiling(Frame.Width), h = (int)NFloat.Ceiling(Frame.Height);
        if (w <= 0 || h <= 0)
            return;
        if (width != w || height != h)
        {
            width = w;
            height = h;
            if (pixels.Length != w * h)
            { pixels = new uint[w * h]; depth = new float[w * h]; }
            Array.Fill(pixels, 0xffedf2f6u);
            Array.Fill(depth, float.NegativeInfinity);
            if (mode == HeadsetMode.Section)
                Section();
            else
            {
                Solid(design.Body, false);
                if (mode == HeadsetMode.Assembled)
                    Solid(design.Lenses, true);
            }
            image.LoadPixels(w, h, MemoryMarshal.AsBytes(pixels.AsSpan()));
        }
        ctx.DrawImage(image, Frame);
    }

    private void Solid(HeadsetMesh mesh, bool lens)
    {
        var rotation = Matrix4x4.CreateRotationY((float)yaw) * Matrix4x4.CreateRotationX((float)pitch);
        float scale = Math.Min(width / 184f, height / 155f);
        var screen = new Vector3[mesh.Points.Count];
        for (int i = 0; i < screen.Length; i++)
        {
            var p = Vector3.Transform(mesh.Points[i] - new Vector3(0, 0, 52), rotation);
            screen[i] = new(width * .5f + p.X * scale, height * .5f - p.Y * scale, p.Z);
        }
        var light = Vector3.Normalize(new Vector3(-.55f, .85f, .7f));
        foreach (var (i, j, k) in mesh.Faces)
        {
            var a = screen[i];
            var b = screen[j];
            var c = screen[k];
            var cross = Vector3.Cross(b - a, c - a);
            if (cross.Z >= -1e-6f)
                continue;
            var normal = Vector3.Normalize(new(-cross.X, cross.Y, -cross.Z * scale));
            float brightness = Math.Max(0, Vector3.Dot(normal, light));
            var rgb = lens ? new Vector3(17, 89, 108) + new Vector3(124, 130, 120) * brightness
                : new Vector3(22, 33, 49) + new Vector3(82, 96, 109) * brightness;
            uint color = 0xff000000u | ((uint)rgb.X << 16) | ((uint)rgb.Y << 8) | (uint)rgb.Z;
            int x0 = Math.Max(0, (int)Math.Min(a.X, Math.Min(b.X, c.X)));
            int x1 = Math.Min(width - 1, (int)Math.Max(a.X, Math.Max(b.X, c.X)));
            int y0 = Math.Max(0, (int)Math.Min(a.Y, Math.Min(b.Y, c.Y)));
            int y1 = Math.Min(height - 1, (int)Math.Max(a.Y, Math.Max(b.Y, c.Y)));
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float u = ((x - a.X) * (c.Y - a.Y) - (y - a.Y) * (c.X - a.X)) / cross.Z;
                    float v = ((y - a.Y) * (b.X - a.X) - (x - a.X) * (b.Y - a.Y)) / cross.Z;
                    if (u < -.00001f || v < -.00001f || u + v > 1.00001f)
                        continue;
                    float z = a.Z + u * (b.Z - a.Z) + v * (c.Z - a.Z);
                    int id = y * width + x;
                    if (z < depth[id])
                        continue;
                    depth[id] = z;
                    pixels[id] = color;
                }
        }
    }

    private void Section()
    {
        float scale = Math.Min(width / 122f, height / 100f);
        float X(float z) => width * .5f + (z - 52) * scale;
        float Y(float y) => height * .5f - y * scale;
        void Line(int y, float from, float to, uint color)
        {
            for (int i = Math.Max(0, (int)X(from)); i < Math.Min(width, (int)X(to)); i++)
                pixels[y * width + i] = color;
        }
        // Even-odd fill of the triangle intersections, including the undercuts.
        void Slice(HeadsetMesh mesh, uint color)
        {
            var rows = Enumerable.Range(0, height).Select(_ => new List<float>()).ToArray();
            float cut = design.Fit.HalfIpd + .001f;
            foreach (var (i, j, k) in mesh.Faces)
            {
                Vector3? first = null;
                void Edge(int u, int v)
                {
                    var a = mesh.Points[u];
                    var b = mesh.Points[v];
                    if ((a.X < cut) == (b.X < cut))
                        return;
                    var p = Vector3.Lerp(a, b, (cut - a.X) / (b.X - a.X));
                    if (first is not { } q)
                    { first = p; return; }
                    if (p.Y < q.Y)
                        (p, q) = (q, p);
                    for (int y = Math.Max(0, (int)Math.Ceiling(Y(p.Y))); y < Math.Min(height, Y(q.Y)); y++)
                        rows[y].Add(float.Lerp(p.Z, q.Z, (y - Y(p.Y)) / (Y(q.Y) - Y(p.Y))));
                }
                Edge(i, j);
                Edge(j, k);
                Edge(k, i);
            }
            for (int y = 0; y < height; y++)
            {
                rows[y].Sort();
                for (int i = 1; i < rows[y].Count; i += 2)
                    Line(y, rows[y][i - 1], rows[y][i], color);
            }
        }
        Slice(design.Body, 0xff24384du);
        Slice(design.Lenses, 0xff14958du);
        for (int y = 0; y < height; y++)
        {
            float dy = Math.Abs(y - height * .5f) / scale;
            if (dy < HeadsetDesign.CaseWidth / 2)
                Line(y, HeadsetDesign.Screen - HeadsetDesign.CaseDepth, HeadsetDesign.Screen, 0xff6273ceu);
            if (dy < 12)
            {
                float r = MathF.Sqrt(144 - dy * dy);
                Line(y, design.EyeHeight - r, design.EyeHeight + r, 0xffc7d4e0u);
            }
            if (dy < .35f)
                Line(y, HeadsetDesign.Screen, design.EyeHeight, 0xffea893bu);
        }
    }
}
