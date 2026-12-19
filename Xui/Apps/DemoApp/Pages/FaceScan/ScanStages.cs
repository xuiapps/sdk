using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Core.UI.Layout;
using Xui.ToolKit.UI.Widgets;
using static Xui.Apps.DemoApp.Pages.Layout.LayoutPreviewStyle;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

public enum ScanStage { Capture, Clouds, Controls, Relax, Smooth, Shell, Preview, Lens }

public sealed class ScanSettings
{
    public int CloudRadius { get; set; } = CloudSmoothing.DefaultRadiusPixels;
    public int Relaxation { get; set; } = 75;
    public int Smoothing { get; set; } = 100;
    public int ThicknessStep { get; set; } = 5;
    public float ThicknessMm => (ThicknessStep + 1) * .5f;
    public int GazeDownDegrees { get; set; }
    public EyeOffset EyeOffset { get; set; }
    public float LensDistanceMm { get; set; } = 15;
    public int LensDiameterMm { get; set; } = LensPlan.DefaultDiameterMm;
    public bool SymmetricLenses { get; set; }
}

public sealed class ScanStages : VerticalStack
{
    private readonly List<Tab> tabs = [];
    public ScanStages(Action<ScanStage> select)
    {
        Add(new Caption());
        var row = new FlexBox { Margin = (0, 8, 4, 8) };
        Add(row);
        foreach (ScanStage step in Enum.GetValues<ScanStage>())
        {
            var tab = new Tab(step) { Id = $"Scan.Tab.{step}", MinimumHeight = 48 };
            tab[FlexBox.Grow] = 1; tab[FlexBox.Basis] = 0;
            tab.Clicked = () => { if (tab.Available) select(step); };
            tabs.Add(tab); row.Add(tab);
        }
        Update(ScanStage.Capture, ScanStage.Capture);
    }
    public void Update(ScanStage current, ScanStage available)
    {
        foreach (var tab in tabs)
        {
            tab.Selected = tab.Stage == current;
            tab.Available = tab.Stage <= available;
            tab.InvalidateRender();
        }
    }

    private sealed class Caption : View
    {
        protected override Size MeasureCore(Size available, IMeasureContext context) => new(80, 19);
        protected override void RenderCore(IContext ctx)
        {
            var design = GetService(typeof(Xui.ToolKit.UI.Design.IDesignSystem)) as Xui.ToolKit.UI.Design.IDesignSystem;
            ctx.SetFill(design?.Colors.Surface.Background ?? Colors.White); ctx.FillRect(Frame);
            ctx.BeginPath(); ctx.MoveTo(Frame.TopLeft); ctx.LineTo(Frame.TopRight);
            ctx.SetStroke(design?.Colors.OutlineVariant ?? Colors.LightGray); ctx.LineWidth = 1; ctx.Stroke();
            ctx.SetFill(Muted); ctx.SetFont(new Font(10, "Inter"));
            ctx.TextBaseline = TextBaseline.Middle; ctx.TextAlign = TextAlign.Center;
            ctx.FillText("modifier stack", new(Frame.Center.X, Frame.Center.Y + 1));
        }
    }

    private sealed class Tab(ScanStage stage) : Button
    {
        public ScanStage Stage => stage;
        public bool Available, Selected;
        protected override Size MeasureCore(Size available, IMeasureContext context) => new(48, 48);
        protected override void RenderCore(IContext ctx)
        {
            var ink = Selected ? Blue : Available ? Ink : Muted;
            ctx.SetFill(Selected ? PaleBlue : Colors.White); ctx.FillRect(Frame);
            ctx.SetStroke(ink); ctx.LineWidth = 1.5f;
            var x = Frame.Center.X; var y = Frame.Top + 16;
            void Line(int ax, int ay, int bx, int by)
            { ctx.MoveTo(new(x + ax, y + ay)); ctx.LineTo(new(x + bx, y + by)); }
            void Ring(int dx, int dy, int r)
            { ctx.MoveTo(new(x + dx + r, y + dy)); ctx.Arc(new(x + dx, y + dy), r, 0, MathF.Tau); }
            ctx.BeginPath();
            switch (stage)
            {
                case ScanStage.Capture:
                    ctx.Rect(new(x - 9, y - 6, 18, 12)); Ring(0, 0, 3); break;
                case ScanStage.Clouds:
                    Ring(-6, 3, 2); Ring(0, -4, 2); Ring(6, 3, 2); break;
                case ScanStage.Controls:
                    Line(-7, 5, -4, -5); Line(-4,-5,7,-4); Line(7,-4,4,6); Line(4,6,-7,5); break;
                case ScanStage.Relax:
                    Line(-9, -4, 9, -4); Line(-9, 4, 9, 4); Ring(-3,-4,2); Ring(4,4,2); break;
                case ScanStage.Smooth:
                    ctx.MoveTo(new(x-9,y+3)); ctx.CurveTo(new(x-2,y-10),new(x+2,y+10),new(x+9,y-3)); break;
                case ScanStage.Shell:
                    Line(-8,-3,0,-7); Line(0,-7,8,-3); Line(8,-3,0,1); Line(0,1,-8,-3);
                    Line(-8,2,0,6); Line(0,6,8,2); break;
                case ScanStage.Preview:
                    ctx.MoveTo(new(x - 10, y));
                    ctx.CurveTo(new(x - 4, y - 9), new(x + 4, y - 9), new(x + 10, y));
                    ctx.CurveTo(new(x + 4, y + 9), new(x - 4, y + 9), new(x - 10, y));
                    Ring(0, 0, 3); break;
                case ScanStage.Lens:
                    Ring(-6, 0, 5); Ring(6, 0, 5); Line(-1, -1, 1, -1); break;
            }
            ctx.Stroke();
            ctx.SetFill(ink); ctx.SetFont(new Font(Frame.Width < 42 ? 9 : 10, "Inter")); ctx.TextAlign = TextAlign.Center;
            ctx.TextBaseline = TextBaseline.Middle;
            ctx.FillText(stage == ScanStage.Capture ? "Scan" : stage.ToString(), new(x, Frame.Top + 36));
        }
    }
}
