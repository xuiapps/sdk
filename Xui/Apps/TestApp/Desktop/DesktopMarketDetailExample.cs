using Xui.Apps.TestApp.Pages;
using Xui.Apps.TestApp.Pages.Market;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using NFloat = System.Runtime.InteropServices.NFloat;
using static Xui.Apps.TestApp.Pages.Market.MarketDrawing;

namespace Xui.Apps.TestApp.Desktop;

/// <summary>One scrolling desktop document, with a single content gutter.</summary>
internal sealed class DesktopMarketDetailExample : Example, IDesktopFullPage
{
    public DesktopMarketDetailExample(MarketStock stock)
    {
        stock.PrepareDetails();
        Id = "Market.Detail";
        Title = stock.Symbol + " · Price History";
        var document = new VerticalStack { Margin = (28, 28, 28, 28) };
        document.Add(new CompanyHeader(stock, Title));
        document.Add(new QuoteSummary(stock) { Margin = (0, 0, 24, 0) });
        document.Add(new PriceChart(stock) { Margin = (0, 0, 28, 0) });
        document.Add(DesktopGallery.Text("THE COMPANY BRIEF", 10, DesktopStyle.Accent, FontWeight.SemiBold,
            (0, 0, 12, 0)));
        document.Add(new DesktopGallery.Paragraph(stock.Description, 14, 22, DesktopStyle.Ink));
        document.Add(new OkButton
        {
            Id = "Market.Detail.OK", Clicked = Close,
            MinimumWidth = 88, MaximumWidth = 88, MinimumHeight = 34, MaximumHeight = 34,
            HorizontalAlignment = HorizontalAlignment.Right, Margin = (28, 0, 0, 0),
        });
        Content = new ScrollView { Id = "Market.DetailScroll", Content = document, ScrollbarEndInset = 0 };
    }

    private void Close()
    {
        if (this.TryFindExampleNavigation(out var navigation)) navigation!.PopExample();
    }

    private sealed class CompanyHeader : ViewCollection
    {
        private readonly MarketStock stock;
        private readonly DesktopGallery.Introduction introduction;
        private bool showLogo;

        public CompanyHeader(MarketStock stock, string title)
        {
            this.stock = stock;
            Add(introduction = new DesktopGallery.Introduction("PERFORMANCE", title,
                stock.Name + " · " + stock.Sector + " · XSIM"));
        }

        protected override Size MeasureCore(Size available, IMeasureContext context)
        {
            showLogo = available.Width >= 600;
            return (available.Width, introduction.Measure((available.Width - (showLogo ? 84 : 0), NFloat.PositiveInfinity), context).Height);
        }

        protected override void ArrangeCore(Rect rect, IMeasureContext context) =>
            introduction.Arrange((rect.X, rect.Y, rect.Width - (showLogo ? 84 : 0), rect.Height), context);

        protected override void RenderCore(IContext context)
        {
            base.RenderCore(context);
            if (showLogo) Logo(context, stock, (Frame.Right - 56, Frame.Y + 28, 56, 56));
        }
    }

    private sealed class QuoteSummary(MarketStock stock) : View
    {
        private static readonly string[] Names = ["OPEN", "HIGH", "LOW", "CLOSE"];
        private readonly string trend = stock.Trend + " · USD";
        private bool wide;

        protected override Size MeasureCore(Size available, IMeasureContext context)
        {
            wide = available.Width >= 780;
            return (available.Width, wide ? 90 : 154);
        }

        protected override void RenderCore(IContext context)
        {
            var x = Frame.X; var y = Frame.Y;
            Text(context, "LAST PRICE", (x, y), Caption, Muted);
            Text(context, stock.Price, (x, y + 19), Price, Ink);
            Text(context, trend, (x, y + 61), Small, Muted);
            var changeX = wide ? x + 200 : Frame.Right;
            var alignment = wide ? TextAlign.Left : TextAlign.Right;
            Text(context, stock.Change, (changeX, y + 27), Strong, stock.IsPositive ? Up : Down, alignment);
            Text(context, "60-session return", (changeX, y + 51), Small, Muted, alignment);
            var start = wide ? x + 340 : x;
            var top = wide ? y : y + 94;
            var width = (Frame.Right - start) / 4;
            for (var i = 0; i < 4; i++)
            {
                Text(context, Names[i], (start + i * width, top), Caption, Muted);
                Text(context, stock.OhlcLabels[i], (start + i * width, top + 27), Strong, Ink);
            }
            Rule(context, Frame.BottomLeft, Frame.BottomRight, Line);
        }
    }

    private sealed class PriceChart(MarketStock stock) : View
    {
        protected override Size MeasureCore(Size available, IMeasureContext context) => (available.Width, 330);

        protected override void RenderCore(IContext context)
        {
            Text(context, "PRICE HISTORY", Frame.TopLeft, Caption, DesktopStyle.Accent);
            Text(context, "60 daily candles · USD", Frame.TopRight, Small, Muted, TextAlign.Right);
            var plot = new Rect(Frame.X, Frame.Y + 32, NFloat.Max(1, Frame.Width - 56), 264);
            MarketDetailCanvas.DrawChart(context, stock, plot);
            Text(context, "SESSION 01", (plot.X, plot.Bottom + 12), Small, Muted);
            Text(context, "SESSION 60", (plot.Right, plot.Bottom + 12), Small, Muted, TextAlign.Right);
        }
    }

    private sealed class OkButton : DesktopNavButton
    {
        public OkButton() { Text = ""; IsSelected = true; }
        protected override void RenderCore(IContext context)
        {
            base.RenderCore(context);
            context.SetFont(new Font(12, "Inter", FontWeight.SemiBold));
            context.SetFill(DesktopStyle.Accent);
            context.TextAlign = TextAlign.Center; context.TextBaseline = TextBaseline.Middle;
            context.FillText("OK", Frame.Center);
        }
    }
}
