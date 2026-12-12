using System.Numerics;
using System.Runtime.InteropServices;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using static Xui.Apps.DemoApp.Pages.Layout.LayoutPreviewStyle;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

public readonly record struct CaptureAngle(float Yaw, float Pitch)
{
    private Vector3 Direction
    {
        get
        {
            float yaw = Yaw * MathF.PI / 180, pitch = Pitch * MathF.PI / 180;
            return new(MathF.Sin(yaw) * MathF.Cos(pitch), MathF.Sin(pitch), MathF.Cos(yaw) * MathF.Cos(pitch));
        }
    }

    public float DistanceFrom(float targetYaw)
    {
        var target = new CaptureAngle(targetYaw, 0).Direction;
        return MathF.Atan2(Vector3.Cross(Direction, target).Length(), Vector3.Dot(Direction, target)) * 180 / MathF.PI;
    }

    // Azimuthal equidistant disk. The rim represents a 90° turn from straight ahead.
    public Vector2 OnDisk()
    {
        var d = Direction;
        var radial = new Vector2(d.X, -d.Y);
        return radial.LengthSquared() < 1e-10f ? default : Vector2.Normalize(radial) * (DistanceFrom(0) / 90);
    }
}

public sealed record RawDepthShot(Vector3[] Points, Vector3 Center, Vector3 ToCamera, CaptureAngle Angle);

public sealed class RawCaptureSet
{
    public const int Limit = 12;
    private readonly List<RawDepthShot> shots = new(Limit);
    public IReadOnlyList<RawDepthShot> Shots => shots;
    public bool Full => shots.Count >= Limit;
    public bool HasTarget(float yaw) => shots.Any(s => s.Angle.DistanceFrom(yaw) <= 8.0001f);
    public int ReferenceIndex => shots.Count == 0 ? -1 :
        Enumerable.Range(0, shots.Count).MinBy(i => shots[i].Angle.DistanceFrom(0));
    public bool Add(RawDepthShot shot)
    {
        if (Full || shot.Points.Length == 0) return false;
        shots.Add(shot);
        return true;
    }
    public void Clear() => shots.Clear();
}

public sealed class RawCaptureGuide(RawCaptureSet set) : View
{
    private static readonly int[] Recommended = [-30, 0, 30];
    public CaptureAngle? Current { get; set; }
    protected override Size MeasureCore(Size available, IMeasureContext context) => new(220, 166);

    protected override void RenderCore(IContext ctx)
    {
        ctx.SetFill(PaleBlue);
        ctx.FillRect(Frame);
        var radius = NFloat.Min(Frame.Width / 2 - 12, (Frame.Height - 36) / 2);
        if (radius <= 0) return;
        var center = new Point(Frame.Center.X, Frame.Top + radius + 3);
        Point Project(CaptureAngle angle)
        {
            var p = angle.OnDisk();
            return new(center.X + (radius - 8) * p.X, center.Y + (radius - 8) * p.Y);
        }
        void Circle(Point p, NFloat r) { ctx.BeginPath(); ctx.Arc(p, r, 0, MathF.Tau); }
        ctx.SetStroke(Muted); ctx.LineWidth = 1;
        Circle(center, radius); ctx.Stroke();
        foreach (int yaw in Recommended)
        {
            var p = Project(new(yaw, 0));
            bool done = set.HasTarget(yaw);
            ctx.SetFill(done ? new Color(0x187748FF) : Muted);
            Circle(p, 6); ctx.Fill();
            if (done)
            {
                ctx.SetStroke(Colors.White); ctx.LineWidth = 1.5f;
                ctx.BeginPath(); ctx.MoveTo(new(p.X - 4, p.Y)); ctx.LineTo(new(p.X - 1, p.Y + 3));
                ctx.LineTo(new(p.X + 4, p.Y - 3)); ctx.Stroke();
            }
        }
        if (Current is CaptureAngle current)
        {
            ctx.SetStroke(Blue); ctx.LineWidth = 2;
            Circle(Project(current), 8); ctx.Stroke();
        }
        ctx.SetFill(new Color(0x32FF48FF));
        foreach (var shot in set.Shots)
        {
            Circle(Project(shot.Angle), 2); ctx.Fill();
            ctx.SetStroke(new Color(0x085526FF)); ctx.LineWidth = .65f; ctx.Stroke();
        }
        ctx.SetFont(new Font(11, "Inter")); ctx.TextAlign = TextAlign.Center;
        ctx.TextBaseline = TextBaseline.Middle; ctx.SetFill(Ink);
        ctx.FillText("Recommended to capture these 3,", new(Frame.Center.X, Frame.Bottom - 22));
        ctx.FillText("but can capture up to 12", new(Frame.Center.X, Frame.Bottom - 9));
    }
}
