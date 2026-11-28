using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.DevKit.UI.Widgets;
using NFloat = System.Runtime.InteropServices.NFloat;

namespace Xui.Apps.TestApp.Desktop;

internal sealed class DesktopOverview : ScrollView
{
    public DesktopOverview(Action<string> navigate)
    {
        Id = "DesktopOverview";
        Content = new OverviewContent(navigate);
    }

    private sealed class OverviewContent : ViewCollection
    {
        private int columns;
        public OverviewContent(Action<string> navigate)
        {
            foreach (var id in new[] { "DesignSystem", "MarketPulse", "OfficeFloorplan", "CanvasTests", "AnimatedHeart", "3D" })
            {
                var demo = DesktopDemoCatalog.All.Single(d => d.Id == id);
                Add(new Feature(demo) { Id = "Featured." + id, MinimumHeight = 172, MaximumHeight = 172, Clicked = () => navigate(id) });
            }
        }
        protected override Size MeasureCore(Size available, IMeasureContext context)
        {
            columns = available.Width >= 850 ? 3 : available.Width >= 530 ? 2 : 1;
            var width = NFloat.Max(1, (available.Width - 48 - (columns - 1) * 16) / columns);
            for (var i = 0; i < Count; i++) this[i].Measure((width, 172), context);
            return (available.Width, 190 + ((Count + columns - 1) / columns) * 188 + 24);
        }
        protected override void ArrangeCore(Rect rect, IMeasureContext context)
        {
            var width = NFloat.Max(1, (rect.Width - 48 - (columns - 1) * 16) / columns);
            for (var i = 0; i < Count; i++) this[i].Arrange((rect.X + 24 + i % columns * (width + 16), rect.Y + 190 + i / columns * 188, width, 172), context);
        }
        protected override void RenderCore(IContext ctx)
        {
            var x = Frame.X + 24;
            DesktopStyle.Surface(ctx, (x, Frame.Y + 24, Frame.Width - 48, 136), new Color(0xEEF0F5FF));
            DesktopStyle.Text(ctx, "NATIVE BY DESIGN", (x + 20, Frame.Y + 44), 10, DesktopStyle.Accent, FontWeight.SemiBold);
            DesktopStyle.Text(ctx, "Small details. Real possibilities.", (x + 20, Frame.Y + 68), Frame.Width < 530 ? 18 : 26, weight: FontWeight.SemiBold);
            DesktopStyle.Text(ctx, "Live graphics, responsive layouts", (x + 20, Frame.Y + 110), 13, DesktopStyle.Muted);
            DesktopStyle.Text(ctx, "and controls you can make your own.", (x + 20, Frame.Y + 130), 13, DesktopStyle.Muted);
            DesktopStyle.Text(ctx, "START EXPLORING", (x, Frame.Y + 171), 10, DesktopStyle.Muted, FontWeight.SemiBold);
            base.RenderCore(ctx);
        }
    }

    private sealed class Feature(DesktopDemo demo) : DesktopNavButton
    {
        protected override void RenderCore(IContext ctx)
        {
            DesktopStyle.Surface(ctx, Frame, DesktopStyle.Canvas);
            base.RenderCore(ctx);
            MobileDemoIcons.Draw(ctx, (Frame.X + 16, Frame.Y + 16), demo.Icon);
            DesktopStyle.Text(ctx, demo.Group, (Frame.X + 58, Frame.Y + 27), 9, DesktopStyle.Muted, FontWeight.SemiBold);
            DesktopStyle.Text(ctx, demo.Title, (Frame.X + 18, Frame.Y + 65), 19, weight: FontWeight.SemiBold);
            var line = demo.Id switch
            {
                "DesignSystem" => "Your palette. Every control.",
                "MarketPulse" => "5,000 rows. Keep scrolling.",
                "OfficeFloorplan" => "A whole office to explore.",
                "CanvasTests" => "The art of drawing in code.",
                "AnimatedHeart" => "A little code, brought to life.",
                _ => "From shaders to the screen.",
            };
            DesktopStyle.Text(ctx, line, (Frame.X + 18, Frame.Y + 97), 12, DesktopStyle.Muted);
            DesktopStyle.Text(ctx, "Explore  →", (Frame.X + 18, Frame.Bottom - 32), 12, DesktopStyle.Accent, FontWeight.SemiBold);
        }
    }
}
