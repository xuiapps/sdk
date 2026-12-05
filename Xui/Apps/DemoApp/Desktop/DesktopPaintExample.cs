using System.Diagnostics;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Core.UI.Input;
using Xui.Core.UI.Layout;
using NFloat = System.Runtime.InteropServices.NFloat;
using static Xui.Apps.DemoApp.Desktop.DesktopGallery;

namespace Xui.Apps.DemoApp.Desktop;

/// <summary>A desktop pointer demo. Every mark remains a retained vector shape.</summary>
internal sealed class DesktopPaintExample : Example, IDesktopFullPage
{
    public DesktopPaintExample()
    {
        Title = "Input playground";
        Content = new PaintWorkspace();
    }

    private enum Tool { Pen, Line, Rectangle, Ellipse }

    private sealed class PaintWorkspace : ViewCollection
    {
        private readonly Introduction introduction;
        private readonly Border toolbox;
        private readonly PaintSurface canvas;
        private readonly Label status;
        private readonly List<DesktopNavButton> tools = [], colors = [], widths = [];
        private readonly VerticalStack strokeOptions;
        private readonly ToolboxButton pressure;
        private NFloat introductionHeight, toolboxHeight;

        public PaintWorkspace()
        {
            Add(introduction = new Introduction("MOUSE & POINTER INPUT", "Vector sketchbook",
                "A little canvas for your next idea.", "Choose a tool, pick an ink, then click and drag to draw."));
            introduction.Margin = 0;
            canvas = new PaintSurface { Id = "PaintCanvas" };
            var groups = new FlexBox
            {
                Id = "PaintToolbar", FlexWrap = FlexBox.Wrap.Wrap,
                FlexAlignItems = FlexBox.AlignItems.FlexStart, FlexAlignContent = FlexBox.AlignContent.FlexStart,
                ColumnGap = 12, RowGap = 18, FlexJustifyContent = FlexBox.JustifyContent.SpaceBetween,
            };
            var toolOptions = Options();
            var toolGroup = Group("TOOLS", toolOptions);
            groups.Add(toolGroup);
            foreach (var tool in Enum.GetValues<Tool>())
            {
                var button = new ToolboxButton(tool.ToString(), tool.ToString(), 76, 48)
                {
                    Id = "PaintTool." + tool, IsSelected = tool == Tool.Pen,
                    Clicked = () => SelectTool(tool),
                };
                toolOptions.Add(button); tools.Add(button);
            }

            var widthOptions = Options();
            strokeOptions = Group("STROKE", widthOptions);
            groups.Add(strokeOptions);
            foreach (var size in new[] { 1, 3, 6 })
            {
                var button = new ToolboxButton(size + " px", "Width", 49, 40, size)
                {
                    Id = "PaintWidth." + size, IsSelected = size == 3,
                    Clicked = () => { canvas.StrokeWidth = size; canvas.UsePressure = false; UpdateSelection(); },
                };
                widthOptions.Add(button); widths.Add(button);
            }
            pressure = new ToolboxButton("Pressure", "Pressure", 156, 32)
            {
                Id = "PaintPressure", Margin = (6, 0, 0, 0),
                Clicked = () => { canvas.UsePressure = true; UpdateSelection(); },
            };
            strokeOptions.Add(pressure);

            var inkOptions = Options();
            groups.Add(Group("INK", inkOptions));
            var palette = new Color[]
            {
                DesktopStyle.Accent, new(0x287ECAFF), new(0x168573FF), DesktopStyle.Ink,
                new(0xD9A21BFF), new(0xD86B32FF), new(0x658D3DFF), new(0x6B7C9FFF),
            };
            var names = new[] { "Violet", "Blue", "Teal", "Graphite", "Amber", "Orange", "Leaf", "Slate" };
            for (var i = 0; i < palette.Length; i++)
            {
                var index = i;
                var swatch = new InkButton(palette[i])
                {
                    Id = "PaintInk." + names[i], IsSelected = i == 0,
                    Clicked = () =>
                    {
                        canvas.Ink = palette[index];
                        for (var j = 0; j < colors.Count; j++) colors[j].IsSelected = j == index;
                    },
                };
                inkOptions.Add(swatch); colors.Add(swatch);
            }
            var actions = Options();
            actions.Add(new ToolboxButton("Undo", "Undo", 76, 32) { Id = "PaintUndo", Clicked = canvas.Undo });
            actions.Add(new ToolboxButton("Clear", "Clear", 76, 32) { Id = "PaintClear", Clicked = canvas.Clear });
            groups.Add(Group("CANVAS", actions));
            Add(toolbox = new Border
            {
                Id = "PaintToolbox", Content = groups, Padding = 12, BorderThickness = 1,
                BorderColor = DesktopStyle.Line, BackgroundColor = Colors.White, CornerRadius = 8,
            });
            Add(canvas);
            Add(status = Text("", 11, DesktopStyle.Muted, FontWeight.Normal));
            canvas.Changed = UpdateStatus;
            UpdateSelection();
        }

        private static FlexBox Options() => new()
        {
            FlexWrap = FlexBox.Wrap.Wrap, ColumnGap = 4, RowGap = 4,
            FlexAlignItems = FlexBox.AlignItems.FlexStart, FlexAlignContent = FlexBox.AlignContent.FlexStart,
        };

        private static VerticalStack Group(string name, View content)
        {
            var group = new VerticalStack { [FlexBox.Basis] = 156, [FlexBox.Shrink] = 0 };
            group.Add(Text(name, 10, DesktopStyle.Muted, FontWeight.SemiBold, (0, 0, 8, 0)));
            group.Add(content);
            return group;
        }

        private void SelectTool(Tool tool)
        {
            var wasPen = canvas.DrawingTool == Tool.Pen;
            canvas.DrawingTool = tool;
            if (wasPen && tool != Tool.Pen) strokeOptions.Remove(pressure);
            else if (!wasPen && tool == Tool.Pen) strokeOptions.Add(pressure);
            UpdateSelection();
        }

        private void UpdateSelection()
        {
            for (var i = 0; i < tools.Count; i++) tools[i].IsSelected = i == (int)canvas.DrawingTool;
            var pressureActive = canvas.DrawingTool == Tool.Pen && canvas.UsePressure;
            pressure.IsSelected = pressureActive;
            for (var i = 0; i < widths.Count; i++)
                widths[i].IsSelected = !pressureActive && canvas.StrokeWidth == (i == 0 ? 1 : i == 1 ? 3 : 6);
            UpdateStatus();
        }

        private void UpdateStatus() => status.Text =
            $"{canvas.DrawingTool}  ·  {canvas.ShapeCount} {(canvas.ShapeCount == 1 ? "shape" : "shapes")}  ·  " +
            (canvas.DrawingTool == Tool.Pen && canvas.UsePressure ? $"Pressure: {canvas.PressureSource}" : "Retained vector paths");

        protected override Size MeasureCore(Size available, IMeasureContext context)
        {
            var width = NFloat.Max(1, available.Width - 56);
            introductionHeight = introduction.Measure((width, NFloat.PositiveInfinity), context).Height;
            toolboxHeight = toolbox.Measure((width, NFloat.PositiveInfinity), context).Height;
            canvas.Measure((width,
                NFloat.Max(1, available.Height - introductionHeight - toolboxHeight - 114)), context);
            status.Measure((width, 20), context);
            return available;
        }

        protected override void ArrangeCore(Rect rect, IMeasureContext context)
        {
            var x = rect.X + 28;
            var width = NFloat.Max(1, rect.Width - 56);
            introduction.Arrange((x, rect.Y + 28, width, introductionHeight), context);
            var y = rect.Y + 28 + introductionHeight + 22;
            toolbox.Arrange((x, y, width, toolboxHeight), context);
            var canvasY = y + toolboxHeight + 14;
            canvas.Arrange((x, canvasY, width,
                NFloat.Max(1, rect.Bottom - canvasY - 42)), context);
            status.Arrange((x, rect.Bottom - 30, width, 20), context);
        }
    }

    private sealed class ToolboxButton : DesktopNavButton
    {
        private readonly string caption, glyph;
        private readonly NFloat width, height, stroke;

        public ToolboxButton(string caption, string glyph, NFloat width, NFloat height, NFloat stroke = default)
        {
            this.caption = caption; this.glyph = glyph; this.width = width; this.height = height; this.stroke = stroke;
            MinimumHeight = MaximumHeight = height;
            this[FlexBox.Shrink] = 0;
        }

        protected override Size MeasureCore(Size available, IMeasureContext context) => (width, height);

        protected override void RenderCore(IContext context)
        {
            base.RenderCore(context);
            var horizontal = height == 32;
            var center = horizontal ? new Point(Frame.X + 15, Frame.Center.Y) : new Point(Frame.Center.X, Frame.Y + 14);
            context.Save(); context.Translate(center);
            context.SetStroke(DesktopStyle.Accent); context.SetFill(DesktopStyle.Accent);
            context.LineWidth = 1.6f; context.LineCap = LineCap.Round; context.LineJoin = LineJoin.Round;
            context.BeginPath();
            switch (glyph)
            {
                case "Pen":
                    context.MoveTo((-7, 7)); context.LineTo((-5, 1)); context.LineTo((4, -8));
                    context.LineTo((8, -4)); context.LineTo((-1, 5)); context.ClosePath();
                    context.MoveTo((2, -6)); context.LineTo((6, -2)); break;
                case "Line":
                    context.MoveTo((-7, 6)); context.LineTo((7, -6)); break;
                case "Rectangle": context.Rect((-8, -6, 16, 12)); break;
                case "Ellipse": context.Ellipse((0, 0), 8, 6, 0, 0, NFloat.Pi * 2); break;
                case "Width":
                    context.LineWidth = stroke; context.MoveTo((-10, 0)); context.LineTo((10, 0)); break;
                case "Pressure":
                    context.MoveTo((-8, 4)); context.CurveTo((-2, -10), (2, 10), (8, -4));
                    context.LineTo((7, 3)); context.CurveTo((0, 12), (-3, -3), (-8, 4));
                    context.Fill(); break;
                case "Undo":
                    context.MoveTo((-7, -3)); context.LineTo((1, -3));
                    context.CurveTo((9, -3), (9, 7), (1, 7));
                    context.MoveTo((-3, -7)); context.LineTo((-7, -3)); context.LineTo((-3, 1)); break;
                case "Clear":
                    context.MoveTo((-7, -5)); context.LineTo((7, -5));
                    context.MoveTo((-3, -8)); context.LineTo((3, -8));
                    context.MoveTo((-5, -3)); context.LineTo((-4, 8)); context.LineTo((4, 8)); context.LineTo((5, -3));
                    context.MoveTo((-1, -1)); context.LineTo((-1, 5));
                    context.MoveTo((2, -1)); context.LineTo((2, 5)); break;
            }
            context.Stroke(); context.Restore();
            context.SetFont(new Font(horizontal ? 11 : 10, "Inter", IsSelected ? FontWeight.SemiBold : FontWeight.Medium));
            context.SetFill(DesktopStyle.Ink); context.TextBaseline = TextBaseline.Middle;
            context.TextAlign = horizontal ? TextAlign.Left : TextAlign.Center;
            context.FillText(caption, horizontal ? new Point(Frame.X + 30, Frame.Center.Y) : new Point(Frame.Center.X, Frame.Bottom - 11));
        }
    }

    private sealed class InkButton(Color ink) : DesktopNavButton
    {
        protected override Size MeasureCore(Size available, IMeasureContext context) => (36, 28);
        protected override void RenderCore(IContext context)
        {
            base.RenderCore(context);
            context.BeginPath(); context.Arc(Frame.Center, 8, 0, NFloat.Pi * 2);
            context.SetFill(ink); context.Fill();
        }
    }

    private readonly record struct StrokePoint(Point Position, NFloat Width);

    private sealed class Mark(Tool tool, Color ink, NFloat width, bool pressure, StrokePoint start)
    {
        public Tool Tool { get; } = tool;
        public Color Ink { get; } = ink;
        public NFloat Width { get; } = width;
        public bool Pressure { get; } = pressure;
        public List<StrokePoint> Points { get; } = [start];
        public Point End { get; set; } = start.Position;
    }

    private sealed class PaintSurface : View
    {
        private readonly List<Mark> marks = [];
        private Mark? pending;
        private int pointer = -1;
        public Tool DrawingTool { get; set; }
        public Color Ink { get; set; } = DesktopStyle.Accent;
        public NFloat StrokeWidth { get; set; } = 3;
        public bool UsePressure { get; set; } = true;
        public string PressureSource { get; private set; } = "automatic";
        private long lastSampleTime;
        private NFloat mouseWidth;
        public int ShapeCount => marks.Count;
        public Action? Changed { get; set; }

        public void Undo()
        {
            CancelDrawing();
            if (marks.Count > 0) marks.RemoveAt(marks.Count - 1);
            Changed?.Invoke(); InvalidateRender();
        }

        public void Clear()
        {
            CancelDrawing(); marks.Clear(); Changed?.Invoke(); InvalidateRender();
        }

        private Point Local(Point point) => new(
            NFloat.Clamp(point.X - Frame.X, 0, Frame.Width), NFloat.Clamp(point.Y - Frame.Y, 0, Frame.Height));

        public override void OnPointerEvent(ref PointerEventRef e, EventPhase phase)
        {
            if (phase != EventPhase.Bubble) return;
            if (e.Type == PointerEventType.Down && pointer == -1 &&
                (e.State.PointerType != PointerType.Mouse || e.State.Button == PointerButton.Left))
            {
                pointer = e.PointerId;
                var pressure = DrawingTool == Tool.Pen && UsePressure;
                lastSampleTime = Stopwatch.GetTimestamp();
                mouseWidth = 6;
                if (pressure) UpdatePressureSource(e.State);
                var width = pressure ? HasDevicePressure(e.State)
                    ? PressureWidth(e.State.Pressure) : mouseWidth : StrokeWidth;
                pending = new Mark(DrawingTool, Ink, StrokeWidth, pressure, new StrokePoint(Local(e.State.Position), width));
                CapturePointer(pointer, PointerGestures.Drag);
                InvalidateRender();
            }
            else if (e.PointerId == pointer)
            {
                if (e.Type is PointerEventType.Move or PointerEventType.Up && pending is not null)
                {
                    if (pending.Tool == Tool.Pen)
                        foreach (ref readonly var state in e.CoalescedStates) AddPoint(state);
                    AddPoint(e.State, e.Type == PointerEventType.Up);
                    if (e.Type == PointerEventType.Up)
                    {
                        marks.Add(pending);
                        pending = null;
                        var captured = pointer; pointer = -1;
                        ReleasePointer(captured);
                        Changed?.Invoke();
                    }
                    InvalidateRender();
                }
                else if (e.Type is PointerEventType.Cancel or PointerEventType.LostCapture)
                    CancelDrawing(e.Type != PointerEventType.LostCapture);
            }
        }

        private static NFloat PressureWidth(NFloat pressure) => 1 + 11 * NFloat.Clamp(pressure, 0, 1);

        private static bool HasDevicePressure(in PointerState state) => state.HasPressure || state.PointerType == PointerType.Pen;

        private void UpdatePressureSource(in PointerState state)
        {
            var source = HasDevicePressure(state) ? "hardware" : "mouse speed";
            if (source == PressureSource) return;
            PressureSource = source;
            Changed?.Invoke();
        }

        private void AddPoint(in PointerState state, bool ending = false)
        {
            if (pending is null) return;
            var point = Local(state.Position);
            pending.End = point;
            if (pending.Tool != Tool.Pen) return;
            var last = pending.Points[^1];
            var dx = point.X - last.Position.X; var dy = point.Y - last.Position.Y;
            var distance = NFloat.Sqrt(dx * dx + dy * dy);
            var width = pending.Width;
            if (pending.Pressure)
            {
                // Release reports zero pressure; preserve the final contact width.
                if (ending) width = last.Width;
                else if (HasDevicePressure(state))
                {
                    UpdatePressureSource(state);
                    width = PressureWidth(state.Pressure);
                }
                else
                {
                    // A standard mouse has no force sensor. Speed provides an explicit,
                    // smoothed pressure simulation rather than treating its zero as force.
                    var now = Stopwatch.GetTimestamp();
                    var seconds = NFloat.Max(0.001f, (NFloat)Stopwatch.GetElapsedTime(lastSampleTime, now).TotalSeconds);
                    lastSampleTime = now;
                    var target = 1 + 11 / (1 + distance / seconds / 220);
                    mouseWidth += (target - mouseWidth) * 0.3f;
                    width = mouseWidth;
                }
            }
            if (distance >= 0.7f) pending.Points.Add(new StrokePoint(point, width));
            else if (pending.Pressure && !ending) pending.Points[^1] = last with { Width = width };
        }

        private void CancelDrawing(bool release = true)
        {
            var captured = pointer; pointer = -1; pending = null;
            if (release && captured != -1) ReleasePointer(captured);
            InvalidateRender();
        }

        protected override void OnDeactivate()
        {
            CancelDrawing(); base.OnDeactivate();
        }

        protected override void RenderCore(IContext context)
        {
            context.Save();
            context.BeginPath(); context.RoundRect(Frame, 8); context.Clip();
            context.SetFill(Colors.White); context.FillRect(Frame);
            context.SetFill(new Color(0xE4E5EBFF));
            for (NFloat y = 20; y < Frame.Height; y += 24)
                for (NFloat x = 20; x < Frame.Width; x += 24)
                    context.FillRect((Frame.X + x, Frame.Y + y, 1, 1));
            if (marks.Count == 0 && pending is null)
            {
                context.SetFont(new Font(22, "Inter", FontWeight.Medium));
                context.SetFill(DesktopStyle.Ink); context.TextAlign = TextAlign.Center; context.TextBaseline = TextBaseline.Middle;
                context.FillText("Make your mark.", (Frame.Center.X, Frame.Center.Y - 14));
                context.SetFont(new Font(12, "Inter")); context.SetFill(DesktopStyle.Muted);
                context.FillText("Click and drag to draw a vector shape.", (Frame.Center.X, Frame.Center.Y + 16));
            }
            context.Translate(Frame.TopLeft);
            foreach (var mark in marks) Draw(context, mark);
            if (pending is not null) Draw(context, pending);
            context.Restore();
            context.BeginPath(); context.RoundRect((Frame.X + 0.5f, Frame.Y + 0.5f, Frame.Width - 1, Frame.Height - 1), 8);
            context.SetStroke(DesktopStyle.Line); context.LineWidth = 1; context.Stroke();
        }

        private static void Draw(IContext context, Mark mark)
        {
            context.SetStroke(mark.Ink); context.SetFill(mark.Ink);
            context.LineWidth = mark.Width; context.LineCap = LineCap.Round; context.LineJoin = LineJoin.Round;
            var start = mark.Points[0].Position; var end = mark.End;
            var bounds = new Rect(NFloat.Min(start.X, end.X), NFloat.Min(start.Y, end.Y),
                NFloat.Abs(end.X - start.X), NFloat.Abs(end.Y - start.Y));
            context.BeginPath();
            switch (mark.Tool)
            {
                case Tool.Pen:
                    if (mark.Pressure) { DrawPressure(context, mark); return; }
                    if (mark.Points.Count == 1)
                    {
                        context.Arc(start, mark.Width / 2, 0, NFloat.Pi * 2); context.Fill(); return;
                    }
                    context.MoveTo(start);
                    for (var i = 1; i < mark.Points.Count; i++) context.LineTo(mark.Points[i].Position);
                    break;
                case Tool.Line: context.MoveTo(start); context.LineTo(end); break;
                case Tool.Rectangle: context.Rect(bounds); break;
                case Tool.Ellipse:
                    context.Ellipse(bounds.Center, bounds.Width / 2, bounds.Height / 2, 0, 0, NFloat.Pi * 2); break;
            }
            context.Stroke();
        }

        private static void DrawPressure(IContext context, Mark mark)
        {
            // A single filled path joins variable-width segments with round caps.
            // Width is retained per sample, so changing tools never changes old marks.
            context.BeginPath();
            for (var i = 0; i < mark.Points.Count; i++)
            {
                var sample = mark.Points[i];
                var radius = sample.Width / 2;
                context.MoveTo((sample.Position.X + radius, sample.Position.Y));
                context.Arc(sample.Position, radius, 0, NFloat.Pi * 2);
                context.ClosePath();
                if (i == 0) continue;
                var previous = mark.Points[i - 1];
                var delta = sample.Position - previous.Position;
                var length = NFloat.Sqrt(delta.X * delta.X + delta.Y * delta.Y);
                if (length < 0.001f) continue;
                var normal = new Vector(-delta.Y / length, delta.X / length);
                context.MoveTo(previous.Position + normal * (previous.Width / 2));
                context.LineTo(previous.Position - normal * (previous.Width / 2));
                context.LineTo(sample.Position - normal * radius);
                context.LineTo(sample.Position + normal * radius);
                context.ClosePath();
            }
            context.Fill();
        }

    }
}
