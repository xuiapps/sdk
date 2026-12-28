using System.Numerics;
using System.Runtime.InteropServices;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using static Xui.Apps.DemoApp.Pages.Layout.LayoutPreviewStyle;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

public readonly record struct CaptureAngle(float Yaw, float Pitch)
{
    public static CaptureAngle FromCameraDirection(float lateral, float vertical, float forward) =>
        new(MathF.Atan2(lateral, forward) * 180 / MathF.PI,
            -MathF.Atan2(vertical, MathF.Sqrt(lateral * lateral + forward * forward)) * 180 / MathF.PI);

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

    // Azimuthal equidistant disk. The rim represents a 35° turn from straight ahead.
    public Vector2 OnDisk()
    {
        var d = Direction;
        var radial = new Vector2(d.X, -d.Y);
        return radial.LengthSquared() < 1e-10f ? default : Vector2.Normalize(radial) * Math.Min(1, DistanceFrom(0) / 35);
    }
}

public sealed class RawCaptureSet
{
    public const int Limit = 3;
    internal static readonly int[] Targets = [-35, 0, 35];
    public static int? Target(CaptureAngle angle)
    {
        foreach (int yaw in Targets) if (angle.DistanceFrom(yaw) <= 8.0001f) return yaw;
        return null;
    }
    private readonly List<RawDepthShot> shots = new(Limit);
    public IReadOnlyList<RawDepthShot> Shots => shots;
    public bool Full => shots.Count >= Limit;
    public bool HasTarget(float yaw) => shots.Any(s => s.Angle.DistanceFrom(yaw) <= 8.0001f);
    public int ReferenceIndex => shots.Count == 0 ? -1 :
        Enumerable.Range(0, shots.Count).MinBy(i => shots[i].Angle.DistanceFrom(0));
    public bool Add(RawDepthShot shot)
    {
        if (shot.Points.Length == 0 || Target(shot.Angle) is not { } target) return false;
        int index = shots.FindIndex(s => Target(s.Angle) == target);
        if (index >= 0) shots[index] = shot;
        else shots.Add(shot);
        return true;
    }
    public void Clear() => shots.Clear();
}

public sealed class RawCaptureGuide(RawCaptureSet set) : View
{
    internal const float VerticalScale = .55f;
    public CaptureAngle? Current { get; set; }
    protected override Size MeasureCore(Size available, IMeasureContext context) => new(240, 124);

    protected override void RenderCore(IContext ctx)
    {
        ctx.SetFill(PaleBlue);
        ctx.FillRect(Frame);
        var radius = NFloat.Min(75, NFloat.Min(Frame.Width / 2 - 12, (Frame.Height - 36) / (2 * VerticalScale)));
        if (radius <= 0) return;
        var center = new Point(Frame.Center.X, Frame.Top + radius * VerticalScale + 4);
        Point Project(CaptureAngle angle)
        {
            var p = angle.OnDisk();
            return new(center.X + (radius - 8) * p.X, center.Y + (radius - 8) * VerticalScale * p.Y);
        }
        void Circle(Point p, NFloat r) { ctx.BeginPath(); ctx.Arc(p, r, 0, MathF.Tau); }
        ctx.SetStroke(Muted); ctx.LineWidth = 1;
        ctx.BeginPath(); ctx.Ellipse(center, radius, radius * VerticalScale, 0, 0, MathF.Tau); ctx.Stroke();
        foreach (int yaw in RawCaptureSet.Targets)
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
        ctx.FillText("Face forward, 35° left and 35° right", new(Frame.Center.X, Frame.Bottom - 22));
        ctx.FillText("Match each dot and tap Capture", new(Frame.Center.X, Frame.Bottom - 9));
    }
}
