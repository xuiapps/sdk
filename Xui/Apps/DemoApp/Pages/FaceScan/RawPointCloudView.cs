using System.Numerics;
using System.Runtime.InteropServices;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Core.UI.Input;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

public sealed class RawPointCloudView(IImage image, IReadOnlyList<Vector3[]> captures, Vector3 initialCenter) : View
{
    private readonly Vector3[][] clouds = captures.ToArray();
    private Vector3 center = initialCenter;
    private RawDepthShot? live;
    private Matrix4x4 liveRotation = Matrix4x4.Identity;
    private int selected = -1;
    private byte[] weights = [];

    public void ShowLive(RawDepthShot? frame)
    {
        live = frame;
        clouds[0] = frame?.Points ?? [];
        if (frame is not null)
        {
            center = frame.Center;
            var up = Math.Abs(frame.ToCamera.Y) < .99f ? Vector3.UnitY : Vector3.UnitX;
            liveRotation = Matrix4x4.Transpose(Matrix4x4.CreateWorld(Vector3.Zero, -frame.ToCamera, up));
        }
        dirty = true;
        InvalidateRender();
    }

    public void SelectCloud(int index, byte[] captureWeights)
    {
        selected = index;
        weights = captureWeights;
        dirty = true;
        InvalidateRender();
    }

    private int first = -1, second = -1;
    private Point a, b;
    public NFloat Zoom { get; private set; } = 1;
    public NFloat Yaw { get; private set; }
    public NFloat Pitch { get; private set; }
    private int width, height;
    private byte[] pixels = [];
    private bool dirty = true;
    private float PixelsPerMm => (float)Zoom * Math.Min(width / 210f, height / (width > height ? 150f : 210f));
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
        if (phase != EventPhase.Bubble || live is not null) return;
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
            float scale = PixelsPerMm;
            var rotation = Matrix4x4.CreateRotationY((float)Yaw * MathF.PI / 180) *
                Matrix4x4.CreateRotationX((float)Pitch * MathF.PI / 180);
            for (int i = 0; i < clouds.Length; i++)
            {
                if (selected >= 0 && selected != i) continue;
                var transform = transforms[i] * liveRotation * rotation;
                for (int j = 0; j < clouds[i].Length; j++)
                {
                    var point = Vector3.Transform(clouds[i][j] - center, transform);
                    int x = (int)MathF.Round(w * .5f + point.X * scale);
                    int y = (int)MathF.Round(h * .5f - point.Y * scale);
                    if ((uint)x >= w || (uint)y >= h) continue;
                    int pixel = y * w + x;
                    if (point.Z <= depths[pixel]) continue;
                    depths[pixel] = point.Z;
                    if (selected >= 0)
                    {
                        uint gray = 54 + (uint)weights[j] * 201 / 255;
                        colors[pixel] = 0xFF000000 | gray * 0x010101;
                        continue;
                    }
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
        if (live is { } shot)
        {
            var scale = PixelsPerMm;
            void Marker(Vector3 p, Color color, int radius)
            {
                var v = Vector3.Transform(p - center, liveRotation);
                ctx.SetStroke(color); ctx.LineWidth = 1.5f; ctx.BeginPath();
                ctx.Arc(new(Frame.Center.X + v.X * scale, Frame.Center.Y - v.Y * scale), radius, 0, MathF.Tau);
                ctx.Stroke();
            }
            Marker(shot.LeftEye, new Color(0x779EFFFF), 3);
            Marker(shot.RightEye, new Color(0x779EFFFF), 3);
            Marker(Vector3.Zero, new Color(0xFFCC55FF), 4);
        }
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
