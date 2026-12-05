using Xui.Apps.DemoApp.Pages;
using Xui.Apps.DemoApp.Pages.Market;
using Xui.Core.Abstract.Events;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Core.UI.Input;
using NFloat = System.Runtime.InteropServices.NFloat;
using static Xui.Apps.DemoApp.Pages.Market.MarketDrawing;

namespace Xui.Apps.DemoApp.Desktop;

/// <summary>A compact desktop table over the same lazily generated market as mobile.</summary>
internal sealed class DesktopMarketExample : Example
{
    public DesktopMarketExample()
    {
        Title = "Market Pulse";
        Content = new MarketTable();
    }

    private sealed class MarketTable : ViewCollection
    {
        private readonly ScrollView scroll;
        private readonly TableHeader header;
        private const int HeaderHeight = 34, FooterHeight = 28;

        public MarketTable()
        {
            Id = "Market.List";
            Add(scroll = new ScrollView
            {
                Id = "Market.Scroll", ScrollbarEndInset = 0,
                Content = new TableRows(MarketData.Shared, Open) { Id = "Market.Grid" },
            });
            Add(header = new TableHeader());
        }

        private void Open(MarketStock stock)
        {
            if (this.TryFindExampleNavigation(out var navigation))
                navigation!.PushExamplePage(new DesktopMarketDetailExample(stock));
        }

        protected override Size MeasureCore(Size available, IMeasureContext context)
        {
            header.Measure((available.Width, HeaderHeight), context);
            scroll.Measure((available.Width, NFloat.Max(1, available.Height - HeaderHeight - FooterHeight)), context);
            return available;
        }

        protected override void ArrangeCore(Rect rect, IMeasureContext context)
        {
            header.Arrange((rect.X, rect.Y, rect.Width, HeaderHeight), context);
            scroll.Arrange((rect.X, rect.Y + HeaderHeight, rect.Width,
                NFloat.Max(1, rect.Height - HeaderHeight - FooterHeight)), context);
        }

        protected override void RenderCore(IContext context)
        {
            context.Save();
            context.BeginPath(); context.RoundRect(Frame, 8); context.Clip();
            context.SetFill(Colors.White); context.FillRect(Frame);
            RenderChild(context, scroll);
            RenderChild(context, header);
            var footer = new Rect(Frame.X, Frame.Bottom - FooterHeight, Frame.Width, FooterHeight);
            context.SetFill(Paper); context.FillRect(footer);
            Rule(context, footer.TopLeft, footer.TopRight, Line);
            Text(context, "5,000 COMPANIES  /  SIMULATED MARKET", (footer.X + 12, footer.Y + 9), Caption, Muted);
            if (footer.Width >= 620)
                Text(context, "Click a row for price history", (footer.Right - 12, footer.Y + 8), Small, Muted, TextAlign.Right);
            context.Restore();
            context.BeginPath(); context.RoundRect((Frame.X + .5f, Frame.Y + .5f, Frame.Width - 1, Frame.Height - 1), 8);
            context.SetStroke(DesktopStyle.Line); context.LineWidth = 1; context.Stroke();
        }
    }

    // Header and rows share exactly the same column arithmetic. Secondary columns
    // disappear on narrow windows; companies never turn into multi-line list tiles.
    private readonly struct Columns
    {
        public readonly NFloat Company, CompanyEnd, Sector, Trend, Note, NoteEnd, Price, Change, History, Volume, End;
        public Columns(NFloat width)
        {
            Company = width >= 450 ? 148 : -1;
            End = width - 20; // Leave room for the vertical scrollbar.
            var right = End;
            Volume = width >= 900 ? right - 116 : -1;
            if (Volume >= 0) right = Volume - 16;
            History = width >= 670 ? right - 112 : -1;
            if (History >= 0) right = History - 20;
            Change = right;
            right -= 90;
            Price = right;
            right -= 94;
            NoteEnd = right;
            Note = width >= 1200 ? right - NFloat.Max(180, (width - 1000) * .6f) : -1;
            if (Note >= 0) right = Note - 16;
            Trend = width >= 1050 ? right - 80 : -1;
            if (Trend >= 0) right = Trend - 16;
            Sector = width >= 810 ? right - 100 : -1;
            CompanyEnd = Sector >= 0 ? Sector - 12 : right;
        }
    }

    private sealed class TableHeader : View
    {
        protected override void RenderCore(IContext context)
        {
            var c = new Columns(Frame.Width);
            context.SetFill(Paper); context.FillRect(Frame);
            Header("#", 38, TextAlign.Right);
            Header("SYMBOL", 88);
            if (c.Company >= 0) Header("COMPANY", c.Company);
            if (c.Sector >= 0) Header("SECTOR", c.Sector);
            if (c.Trend >= 0) Header("TREND", c.Trend);
            if (c.Note >= 0) Header("MARKET NOTE", c.Note);
            Header("LAST PRICE", c.Price, TextAlign.Right);
            Header("CHANGE", c.Change, TextAlign.Right);
            if (c.History >= 0) Header("60 SESSIONS", c.History);
            if (c.Volume >= 0) Header("VOLUME / VENUE", c.End, TextAlign.Right);
            Rule(context, Frame.BottomLeft, Frame.BottomRight, DesktopStyle.Line);

            void Header(string text, NFloat x, TextAlign align = TextAlign.Left) =>
                Text(context, text, (Frame.X + x, Frame.Y + 12), Caption, Muted, align);
        }
    }

    private sealed class TableRows(MarketData data, Action<MarketStock> open) : View
    {
        private const int RowHeight = 34;
        private static readonly Font RowFont = new(12, "Inter"), TickerFont = new(11, "Inter", FontWeight.SemiBold);
        private static readonly Color Hover = new(0xF4F0FCFF), Selection = new(0xEDE6FAFF);
        private readonly Dictionary<string, string> fittedText = new();
        private NFloat fittedWidth = -1;
        private int hovered = -1, selected = -1, pressed = -1, pointer = -1;

        protected override Size MeasureCore(Size available, IMeasureContext context) =>
            (NFloat.IsFinite(available.Width) ? available.Width : 980, data.Count * RowHeight);

        protected override void RenderCore(IContext context)
        {
            if (fittedWidth != Frame.Width)
            {
                fittedText.Clear();
                fittedWidth = Frame.Width;
            }
            Span<char> rowNumber = stackalloc char[4];
            var visible = RenderCullingFrame ?? Frame;
            var first = Math.Clamp((int)NFloat.Floor((visible.Top - Frame.Top) / RowHeight), 0, data.Count);
            var end = Math.Clamp((int)NFloat.Ceiling((visible.Bottom - Frame.Top) / RowHeight), first, data.Count);
            var c = new Columns(Frame.Width);
            context.SetFill(Colors.White); context.FillRect(visible);
            for (var i = first; i < end; i++)
            {
                var stock = data[i];
                var y = Frame.Y + i * RowHeight;
                if (i == selected || i == hovered || i == pressed)
                {
                    context.SetFill(i == selected || i == pressed ? Selection : Hover);
                    context.FillRect((Frame.X, y, Frame.Width, RowHeight));
                }
                (i + 1).TryFormat(rowNumber, out var digits);
                context.SetFont(Small); context.SetFill(Muted);
                context.TextAlign = TextAlign.Right; context.TextBaseline = TextBaseline.Top;
                context.FillText(rowNumber[..digits], (Frame.X + 38, y + 11));
                Logo(context, stock, (Frame.X + 58, y + 6, 22, 22));
                Text(context, stock.Symbol, (Frame.X + 88, y + 11), TickerFont, DesktopStyle.Accent);
                if (c.Company >= 0)
                    Cell(context, stock.Name, (Frame.X + c.Company, y, NFloat.Max(1, c.CompanyEnd - c.Company), RowHeight), RowFont, Ink);
                if (c.Sector >= 0) Cell(context, stock.Sector, (Frame.X + c.Sector, y, 100, RowHeight), RowFont, Muted);
                if (c.Trend >= 0)
                    Cell(context, stock.Trend, (Frame.X + c.Trend, y, 80, RowHeight), RowFont, Muted);
                if (c.Note >= 0)
                    Cell(context, MarketNote(stock), (Frame.X + c.Note, y, c.NoteEnd - c.Note, RowHeight), RowFont, Muted);
                Text(context, stock.Price, (Frame.X + c.Price, y + 10), RowFont, Ink, TextAlign.Right);
                Text(context, stock.Change, (Frame.X + c.Change, y + 10), RowFont, stock.IsPositive ? Up : Down, TextAlign.Right);
                if (c.History >= 0)
                    Sparkline(context, stock, (Frame.X + c.History, y + 7, 112, 20));
                if (c.Volume >= 0)
                    Text(context, stock.Volume, (Frame.X + c.End, y + 11), Small, Muted, TextAlign.Right);
                Rule(context, (Frame.X, y + RowHeight), (Frame.Right, y + RowHeight), Line);
            }
        }

        // Summary copy stays independent of the deferred OHLC/detail payload.
        private static string MarketNote(MarketStock stock) => stock.Trend switch
        {
            "Bullish" => "Buyers are lifting the trading range, with stronger closes across recent sessions.",
            "Bearish" => "Selling pressure is weighing on prices as recent rebounds lose momentum.",
            _ => "Trading remains range-bound as buyers and sellers wait for a clearer direction.",
        };

        private void Cell(IContext context, string text, Rect bounds, Font font, Color color)
        {
            context.Save(); context.BeginPath(); context.Rect(bounds); context.Clip();
            if (!fittedText.TryGetValue(text, out var fitted))
            {
                context.SetFont(font);
                fitted = text;
                if (context.MeasureText(text).Size.Width > bounds.Width)
                {
                    var available = NFloat.Max(0, bounds.Width - context.MeasureText("…").Size.Width);
                    var lo = 0;
                    var hi = text.Length;
                    while (lo < hi)
                    {
                        var mid = (lo + hi + 1) / 2;
                        if (context.MeasureText(text.AsSpan(0, mid)).Size.Width <= available) lo = mid;
                        else hi = mid - 1;
                    }
                    fitted = string.Concat(text.AsSpan(0, lo).TrimEnd(), "…");
                }
                fittedText[text] = fitted;
            }
            Text(context, fitted, (bounds.X, bounds.Y + 10), font, color);
            context.Restore();
        }

        public override void OnPointerEvent(ref PointerEventRef e, EventPhase phase)
        {
            if (e.PointerId == pointer && e.Type is PointerEventType.Cancel or PointerEventType.LostCapture)
            {
                var captured = pointer;
                pointer = pressed = hovered = -1;
                if (e.Type != PointerEventType.LostCapture) ReleasePointer(captured);
                InvalidateRender();
                return;
            }
            var index = RowAt(e.State.Position);
            if (e.State.PointerType == PointerType.Mouse && e.Type is PointerEventType.Move or PointerEventType.Enter or PointerEventType.Leave)
            {
                var next = e.Type == PointerEventType.Leave ? -1 : index;
                if (hovered != next) { hovered = next; InvalidateRender(); }
            }
            if (phase != EventPhase.Tunnel) return;
            if (e.Type == PointerEventType.Down && pointer == -1 && index >= 0 &&
                (e.State.PointerType != PointerType.Mouse || e.State.Button == PointerButton.Left))
            {
                pointer = e.PointerId; pressed = index;
                CapturePointer(pointer, PointerGestures.Tap);
                InvalidateRender();
            }
            else if (e.PointerId == pointer && e.Type == PointerEventType.Up)
            {
                var clicked = pressed == index;
                var captured = pointer;
                pointer = pressed = -1;
                ReleasePointer(captured);
                if (clicked) { selected = index; open(data[index]); }
                InvalidateRender();
            }
        }

        public override void OnScrollWheel(ref ScrollWheelEventRef e)
        {
            if (hovered != -1) { hovered = -1; InvalidateRender(); }
        }

        protected override void OnDeactivate()
        {
            var captured = pointer;
            pointer = pressed = hovered = -1;
            if (captured != -1) ReleasePointer(captured);
            base.OnDeactivate();
        }

        private int RowAt(Point point)
        {
            if (!Frame.Contains(point)) return -1;
            var index = (int)((point.Y - Frame.Y) / RowHeight);
            return index >= 0 && index < data.Count ? index : -1;
        }
    }
}
