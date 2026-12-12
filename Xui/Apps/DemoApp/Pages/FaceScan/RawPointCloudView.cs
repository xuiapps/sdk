using System.Numerics;
using System.Runtime.InteropServices;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Core.UI.Input;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

public sealed class RawPointCloudView(IImage image, IReadOnlyList<Vector3[]> captures, Vector3 center) : View
{
    private int first = -1, second = -1;
    private Point a, b;
    public NFloat Zoom { get; private set; } = 1;
    public NFloat Yaw { get; private set; }
    public NFloat Pitch { get; private set; }
    private int width, height;
    private byte[] pixels = [];
    private bool dirty = true;
    private float[] depths = [];
    private readonly Matrix4x4[] transforms = Enumerable.Repeat(Matrix4x4.Identity, captures.Count).ToArray();

    public void SetAlignment(int index, CloudFit fit, float fraction)
    {
        transforms[index] = fit.At(fraction);
        dirty = true;
        InvalidateRender();
    }

    public override void OnPointerEvent(ref PointerEventRef e, EventPhase phase)
    {
        if (phase != EventPhase.Bubble) return;
        var id = e.PointerId;
        var position = e.State.Position;
        if (e.Type == PointerEventType.Down)
        {
            if (first < 0) (first, a) = (id, position);
            else if (second < 0 && first != id) (second, b) = (id, position);
            else return;
            CapturePointer(id, PointerGestures.Drag);
        }
        else if (id == first || id == second)
        {
            if (e.Type == PointerEventType.Move)
            {
                if (second < 0)
                {
                    var delta = position - a;
                    Yaw = (Yaw + 180 * delta.X / NFloat.Max(1, Frame.Width)) % 360;
                    Pitch = NFloat.Clamp(Pitch + 180 * delta.Y / NFloat.Max(1, Frame.Height), -90, 90);
                    a = position;
                }
                else
                {
                    var before = (a - b).Magnitude;
                    if (id == first) a = position; else b = position;
                    if (before > 1) Zoom = NFloat.Clamp(Zoom * (a - b).Magnitude / before, 0.25f, 8);
                }
                dirty = true;
                InvalidateRender();
            }
            else if (e.Type is PointerEventType.Up or PointerEventType.Cancel or PointerEventType.LostCapture)
            {
                if (id == first) (first, a) = (second, b);
                second = -1;
                if (e.Type != PointerEventType.LostCapture) ReleasePointer(id);
            }
        }
    }

    protected override void RenderCore(IContext ctx)
    {
        int w = (int)NFloat.Ceiling(Frame.Width), h = (int)NFloat.Ceiling(Frame.Height);
        if (w <= 0 || h <= 0) return;
        if (w != width || h != height)
        {
            (width, height) = (w, h);
            pixels = new byte[checked(w * h * 4)];
            depths = new float[w * h];
            dirty = true;
        }
        if (dirty)
        {
            Array.Fill(depths, float.NegativeInfinity);
            var colors = MemoryMarshal.Cast<byte, uint>(pixels.AsSpan());
            colors.Fill(0xFF14232D);
            float scale = (float)Zoom * Math.Min(w, h) / 210;
            var rotation = Matrix4x4.CreateRotationY((float)Yaw * MathF.PI / 180) *
                Matrix4x4.CreateRotationX((float)Pitch * MathF.PI / 180);
            for (int i = 0; i < captures.Count; i++)
            {
                var transform = transforms[i] * rotation;
                foreach (var sample in captures[i])
                {
                    var point = Vector3.Transform(sample - center, transform);
                    int x = (int)MathF.Round(w * .5f + point.X * scale);
                    int y = (int)MathF.Round(h * .5f - point.Y * scale);
                    if ((uint)x >= w || (uint)y >= h) continue;
                    int pixel = y * w + x;
                    if (point.Z <= depths[pixel]) continue;
                    depths[pixel] = point.Z;
                    uint tone = (uint)Math.Clamp(165 + point.Z, 70, 235);
                    colors[pixel] = (i == 0 ? 0 : 1 + (i - 1) % 4) switch
                    {
                        1 => 0xFF000000 | tone / 3 << 16 | tone << 8 | (tone + 10),
                        2 => 0xFF000000 | (tone + 15) << 16 | (tone * 2 / 3) << 8 | tone / 3,
                        3 => 0xFF000000 | tone << 16 | (tone / 2) << 8 | tone,
                        4 => 0xFF000000 | (tone / 2) << 16 | tone << 8 | tone / 3,
                        _ => 0xFF000000 | tone << 16 | tone << 8 | tone
                    };
                }
            }
            image.LoadPixels(w, h, pixels);
            dirty = false;
        }
        ctx.DrawImage(image, Frame);
    }

    protected override void OnDeactivate()
    {
        int oldFirst = first, oldSecond = second;
        first = second = -1;
        if (oldFirst >= 0) ReleasePointer(oldFirst);
        if (oldSecond >= 0) ReleasePointer(oldSecond);
        image.LoadPixels(1, 1, [0, 0, 0, 0]);
        pixels = [];
        depths = [];
        width = height = 0;
        base.OnDeactivate();
    }
}
