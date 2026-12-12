using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.ToolKit.UI.Widgets;
using static Xui.Apps.DemoApp.Pages.Layout.LayoutPreviewStyle;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

public sealed class ScanSelection : VerticalStack
{
    private sealed class Choice(CaptureAngle? pose) : Button
    {
        public bool Selected { get; set; }

        protected override Size MeasureCore(Size available, IMeasureContext context)
        {
            context.SetFont(new Font(15, "Inter"));
            return new(context.MeasureText(Text).Size.Width + 64, 44);
        }

        protected override void RenderCore(IContext ctx)
        {
            var ink = Selected ? Blue : Ink;
            ctx.SetFill(Selected ? PaleBlue : Colors.White);
            ctx.FillRect(Frame);
            ctx.SetFont(new Font(15, "Inter"));
            ctx.TextBaseline = TextBaseline.Middle;
            ctx.TextAlign = TextAlign.Left;
            ctx.SetFill(ink);
            ctx.FillText(Text, new(Frame.Left + 12, Frame.Center.Y));
            if (pose is not { } angle) return;

            var center = new Point(Frame.Right - 26, Frame.Center.Y);
            ctx.SetStroke(Muted);
            ctx.LineWidth = 1;
            ctx.BeginPath(); ctx.Arc(center, 15, 0, MathF.Tau); ctx.Stroke();
            var position = angle.OnDisk();
            ctx.SetFill(Blue);
            ctx.BeginPath();
            ctx.Arc(new(center.X + 12 * position.X, center.Y + 12 * position.Y), 3, 0, MathF.Tau);
            ctx.Fill();
        }
    }

    public ScanSelection(IReadOnlyList<RawDepthShot> shots, Action<int> select)
    {
        var rows = new VerticalStack();
        var choices = new List<Choice>();
        void AddChoice(VerticalStack parent, string title, int index, CaptureAngle? pose)
        {
            var row = new Choice(pose)
            {
                Text = title, MinimumHeight = 44, HorizontalAlignment = HorizontalAlignment.Stretch,
                Selected = index == -1
            };
            row.Clicked = () =>
            {
                foreach (var choice in choices)
                {
                    choice.Selected = choice == row;
                    choice.InvalidateRender();
                }
                select(index);
            };
            choices.Add(row);
            parent.Add(row);
        }
        for (int i = 0; i < shots.Count; i++)
            AddChoice(rows, $"Scan {i + 1}", i, shots[i].Angle);
        var height = 44 * Math.Min(3, shots.Count);
        Add(new ScrollView { Content = rows, MinimumHeight = height, MaximumHeight = height });
        AddChoice(this, "Show all", -1, null);
    }
}
