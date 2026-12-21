using System.Numerics;
using System.Runtime.InteropServices;
using Xui.Core.Canvas;
using Xui.Core.Math2D;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>Names follow the wearer through rotation. Place the text in screen space.</summary>
internal sealed class MaskLabels
{
    private static readonly Color Yellow = new(0xFFDC48FF), Blue = new(0x63BCFFFF),
        Green = new(0x49F498FF), Ink = new(0x0F1E2EFF);
    private readonly record struct Mark(string Name, Vector3 Position, Color Color, NFloat Radius,
        int Side, int Row, Vector3? Parent = null);
    private readonly List<Mark> marks = [];
    private readonly List<(Mark Mark, Point Point)> visible = [];
    private readonly List<Rect> occupied = [];
    private readonly List<(Mark Mark, Rect Box)> labels = [];

    internal MaskLabels(MaskContours plan)
    {
        void Add(string name, Vector3? position, Color color, NFloat radius, int side, int row)
        {
            if (position is { } p) marks.Add(new(name, p, color, radius, side, row));
        }
        void Rim(MaskContours.Rim rim, string suffix, int outward)
        {
            Add("N" + suffix, rim.Marks[0], Yellow, 5, 0, outward);
            foreach (int side in new[] { -1, 1 })
            {
                string eye = side > 0 ? "L" : "R";
                Add(eye + "T" + suffix, rim.Marks[side > 0 ? 3 : 4], Blue, 4.5f, side, -1);
                Add(eye + "C" + suffix, rim.Marks[side > 0 ? 2 : 5], Green, 4.5f, side * outward, -1);
                Add(eye + "B" + suffix, rim.Marks[side > 0 ? 1 : 6], Blue, 4.5f, side, 1);
            }
        }
        Rim(plan.Inner, "I", -1);
        Rim(plan.Outer, "O", 1);
        // Give the junction labels room inside the openings, clear of the bridge.
        foreach (var eye in plan.Eyes)
            Add(eye.Side > 0 ? "LJ" : "RJ", eye.Junction, Green, 4.5f, 2 * eye.Side, 1);
        int anchors = marks.Count;
        for (int i = 0; i < anchors; i++)
        {
            var a = marks[i];
            int number = 0;
            foreach (var handle in plan.Handles)
            {
                if (handle.Anchor != a.Position) continue;
                string name = a.Name == "NI"
                    ? (handle.Control.X > a.Position.X ? "NIL" : "NIR")
                    : a.Name + ++number;
                marks.Add(new(name, handle.Control, a.Color, 2.3f, 0, -1, a.Position));
            }
        }
    }

    internal void Draw(IContext ctx, Rect frame, NFloat zoom, Func<Vector3?, bool, Point?> project)
    {
        visible.Clear();
        occupied.Clear();
        labels.Clear();
        ctx.BeginPath();
        foreach (var mark in marks)
        {
            // A tangent handle can lie under the skin. Use its anchor for occlusion.
            if (project(mark.Position, mark.Parent.HasValue) is not { } p) continue;
            if (mark.Parent is { } parent)
            {
                if (project(parent, false) is not { } anchor) continue;
                ctx.MoveTo(anchor); ctx.LineTo(p);
            }
            visible.Add((mark, p));
            var r = mark.Radius + 1;
            occupied.Add(new(p.X - r, p.Y - r, 2 * r, 2 * r));
        }
        ctx.SetStroke(new Color(0x878D96FF)); ctx.LineWidth = 1; ctx.Stroke();

        // Reserve all dots first, then landmarks before the smaller handle names.
        ctx.BeginPath();
        foreach (var (mark, p) in visible)
        {
            if (mark.Parent.HasValue && zoom < 2) continue;
            if (Place(mark, p, frame) is not { } box) continue;
            occupied.Add(box.Expand(1));
            labels.Add((mark, box));
            ctx.MoveTo(p); ctx.LineTo(box.Center);
        }
        ctx.SetStroke(new Color(0x0F1E2ECC)); ctx.LineWidth = 1; ctx.Stroke();
        foreach (var (mark, p) in visible)
        {
            ctx.BeginPath(); ctx.Arc(p, mark.Radius, 0, MathF.Tau);
            ctx.SetFill(mark.Color); ctx.Fill();
            ctx.SetStroke(Ink); ctx.LineWidth = mark.Parent.HasValue ? .85f : 1.35f; ctx.Stroke();
        }
        ctx.TextBaseline = TextBaseline.Middle;
        ctx.TextAlign = TextAlign.Center;
        ctx.SetFont(new Font(10, "Inter", FontWeight.SemiBold));
        foreach (var (mark, box) in labels)
        {
            ctx.BeginPath(); ctx.RoundRect(box, 4);
            ctx.SetFill(new Color(0x0F1E2EED)); ctx.Fill();
            ctx.SetFill(mark.Color); ctx.FillText(mark.Name, box.Center);
        }
    }

    private Rect? Place(Mark mark, Point p, Rect frame)
    {
        NFloat w = 8 + 7 * mark.Name.Length;
        for (int extra = 0; extra <= 36; extra += 12)
        for (int i = 0; i <= Directions.Length; i++)
        {
            int dx = i == 0 ? mark.Side : Directions[i - 1].X;
            int dy = i == 0 ? mark.Row : Directions[i - 1].Y;
            var box = new Rect(p.X + dx * (w / 2 + 7 + extra) - w / 2,
                p.Y + dy * (15 + extra) - 8, w, 16);
            if (!frame.Contains(box.TopLeft) || !frame.Contains(box.BottomRight)) continue;
            bool free = true;
            foreach (var other in occupied)
                if (box.Intersects(other)) { free = false; break; }
            if (free) return box;
        }
        return null;
    }

    private static readonly (int X, int Y)[] Directions =
        [(0, -1), (0, 1), (-1, 0), (1, 0), (-1, -1), (1, -1), (-1, 1), (1, 1)];
}
