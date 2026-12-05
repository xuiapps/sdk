using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Core.UI.Layout;
using NFloat = System.Runtime.InteropServices.NFloat;
using static Xui.Apps.DemoApp.Desktop.DesktopGallery;

namespace Xui.Apps.DemoApp.Desktop;

internal sealed class DesktopFlexboxExample : Example, IDesktopFullPage
{
    public DesktopFlexboxExample()
    {
        Title = "Flexbox";
        var document = new VerticalStack { Margin = (28, 28, 40, 28) };
        document.Add(new Introduction("ONE-DIMENSIONAL LAYOUT", Title,
            "Let views flow, grow and align with the available space.",
            "These are live FlexBox layouts. Resize the window to see how they adapt."));
        document.Add(Group("Direction & Wrapping", "Choose an axis, then decide what happens when a row runs out of room.",
            Card("Row", "Rows", "Place items along the horizontal axis, with a consistent gap.",
                "FlexDirection = FlexBox.Direction.Row;\nColumnGap = 8;", Items()),
            Card("Column", "Columns", "Switch the main axis to stack the same items vertically.",
                "FlexDirection = FlexBox.Direction.Column;\nRowGap = 8;", Items(direction: FlexBox.Direction.Column)),
            Card("Wrapping", "Live wrapping", "The container changes width. Items flow onto the next line as space runs out.",
                "FlexWrap = FlexBox.Wrap.Wrap;", Items(wrap: true), animateWidth: true)));
        document.Add(Group("Flexible Sizing", "Distribute spare space or shrink items when the container is constrained.",
            Card("Equal", "Equal shares", "A zero basis and equal growth divide the row into three equal parts.",
                "item[FlexBox.Basis] = 0;\nitem[FlexBox.Grow] = 1;", Items(weights: [1, 1, 1])),
            Card("Weighted", "Weighted growth", "Give the middle item twice the share of the available width.",
                "middle[FlexBox.Grow] = 2;", Items(weights: [1, 2, 1])),
            Card("Shrink", "Making room", "Three 160-pixel bases shrink together to fit the available row.",
                "item[FlexBox.Basis] = 160;\nitem[FlexBox.Shrink] = 1;", Items(shrink: true))));
        document.Add(Group("Alignment & Distribution", "Control placement along the main axis and across it.",
            Card("Center", "Centered content", "Keep the group together at the center of the row.",
                "FlexJustifyContent = FlexBox.JustifyContent.Center;", Items(justify: FlexBox.JustifyContent.Center)),
            Card("Between", "Space between", "Anchor the outer items to the edges and distribute the space between them.",
                "FlexJustifyContent = FlexBox.JustifyContent.SpaceBetween;", Items(justify: FlexBox.JustifyContent.SpaceBetween)),
            Card("CrossAxis", "Cross-axis alignment", "Different-height items share a center along the cross axis.",
                "FlexAlignItems = FlexBox.AlignItems.Center;", Items(variedHeights: true))));
        Content = new ScrollView { Id = "DesktopFlexboxScroll", Content = document };
    }

    private static Section Group(string title, string description, params SampleCard[] cards) =>
        new(title, description, cards) { MinimumCardWidth = 300 };

    private static SampleCard Card(string id, string title, string description, string code, FlexBox flex, bool animateWidth = false) =>
        new("FlexCard." + id, title, description, code, new FlexPreview(flex, animateWidth), 208);

    private static FlexBox Items(FlexBox.Direction direction = FlexBox.Direction.Row, bool wrap = false,
        int[]? weights = null, bool shrink = false, FlexBox.JustifyContent justify = FlexBox.JustifyContent.FlexStart,
        bool variedHeights = false)
    {
        var flex = new FlexBox
        {
            FlexDirection = direction, FlexWrap = wrap ? FlexBox.Wrap.Wrap : FlexBox.Wrap.NoWrap,
            FlexAlignItems = FlexBox.AlignItems.Center, FlexAlignContent = FlexBox.AlignContent.Center,
            FlexJustifyContent = justify, ColumnGap = 8, RowGap = 8,
        };
        var colors = new Color[] { new(0xEBE5FAFF), new(0xE3EDF9FF), new(0xDEF2EEFF) };
        for (var i = 0; i < (wrap ? 6 : 3); i++)
        {
            var label = Text(weights is null ? ((char)('A' + i)).ToString() : weights[i].ToString(),
                12, DesktopStyle.Ink, FontWeight.SemiBold);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.VerticalAlignment = VerticalAlignment.Middle;
            var item = new Border
            {
                BackgroundColor = colors[i % 3], BorderColor = new Color(0x66558230), BorderThickness = 1,
                CornerRadius = 6, Content = label,
                MinimumWidth = direction == FlexBox.Direction.Column ? 110 : 40,
                MinimumHeight = variedHeights ? 38 + i * 24 : 36,
                MaximumHeight = variedHeights ? 38 + i * 24 : 36,
            };
            item[FlexBox.Shrink] = shrink ? 1 : 0;
            if (direction == FlexBox.Direction.Row) item[FlexBox.Basis] = 56;
            if (weights is not null) { item[FlexBox.Basis] = 0; item[FlexBox.Grow] = weights[i]; }
            if (shrink) item[FlexBox.Basis] = 160;
            flex.Add(item);
        }
        return flex;
    }

    private sealed class FlexPreview : ViewCollection
    {
        private readonly FlexBox flex;
        private readonly bool animateWidth;
        private TimeSpan? start;
        private NFloat progress;

        public FlexPreview(FlexBox flex, bool animateWidth)
        {
            this.flex = flex;
            this.animateWidth = animateWidth;
            Add(flex);
        }

        protected override void OnActivate()
        {
            base.OnActivate();
            start = null;
            if (animateWidth) RequestAnimationFrame();
        }

        protected override void AnimateCore(TimeSpan previous, TimeSpan current)
        {
            if (!animateWidth) return;
            start ??= current;
            progress = (1 - NFloat.Cos((NFloat)(current - start.Value).TotalSeconds * NFloat.Pi / 3)) / 2;
            InvalidateArrange(); InvalidateRender(); RequestAnimationFrame();
        }

        protected override Size MeasureCore(Size available, IMeasureContext context)
        {
            flex.Measure((NFloat.Max(1, available.Width - 20), NFloat.Max(1, available.Height - 20)), context);
            return available;
        }

        protected override void ArrangeCore(Rect rect, IMeasureContext context)
        {
            var width = NFloat.Max(1, rect.Width - 20) * (1 - progress * 0.38f);
            flex.Arrange((rect.Center.X - width / 2, rect.Y + 10, width, rect.Height - 20), context);
        }

        protected override void RenderCore(IContext context)
        {
            context.BeginPath(); context.RoundRect((flex.Frame.X - 8, Frame.Y + 2, flex.Frame.Width + 16, Frame.Height - 4), 8);
            context.SetFill(Colors.White); context.Fill();
            context.SetStroke(DesktopStyle.Line); context.LineWidth = 1; context.Stroke();
            base.RenderCore(context);
        }
    }
}
