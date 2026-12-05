using Xui.Apps.DemoApp.Pages.Canvas;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Core.UI.Layout;
using NFloat = System.Runtime.InteropServices.NFloat;

namespace Xui.Apps.DemoApp.Desktop;

/// <summary>Shared desktop document, wrapping cards and caption styling.</summary>
internal static class DesktopGallery
{
    internal sealed class Introduction : VerticalStack
    {
        public Introduction(string eyebrow, string title, string description, string? detail = null)
        {
            Margin = (0, 0, 32, 0);
            Add(Text(eyebrow, 10, DesktopStyle.Accent, FontWeight.SemiBold, (0, 0, 10, 0)));
            Add(Text(title, 34, DesktopStyle.Ink, FontWeight.SemiBold, (0, 0, 12, 0)));
            Add(new Paragraph(description, 14, 21, DesktopStyle.Ink));
            if (!string.IsNullOrEmpty(detail))
                Add(new Paragraph(detail, 13, 20, DesktopStyle.Muted) { Margin = (4, 0, 0, 0) });
        }
    }

    internal sealed class Section : ViewCollection
    {
        private readonly Label heading;
        private readonly Paragraph description;
        private readonly CardGrid cards;
        private NFloat descriptionHeight, cardsHeight;

        public NFloat MinimumCardWidth { get => cards.MinimumCardWidth; init => cards.MinimumCardWidth = value; }
        public bool FillRow { get => cards.FillRow; init => cards.FillRow = value; }

        public Section(string title, string copy, params SampleCard[] samples)
        {
            Id = "GallerySection." + title;
            Margin = (0, 0, 36, 0);
            Add(heading = Text(title, 20, DesktopStyle.Ink, FontWeight.SemiBold));
            Add(description = new Paragraph(copy, 12, 18, DesktopStyle.Muted));
            Add(cards = new CardGrid(samples));
        }

        protected override Size MeasureCore(Size available, IMeasureContext context)
        {
            heading.Measure((available.Width, 26), context);
            descriptionHeight = description.Measure((available.Width, NFloat.PositiveInfinity), context).Height;
            cardsHeight = cards.Measure((available.Width, NFloat.PositiveInfinity), context).Height;
            return (available.Width, 26 + descriptionHeight + 18 + cardsHeight);
        }

        protected override void ArrangeCore(Rect rect, IMeasureContext context)
        {
            heading.Arrange((rect.X, rect.Y, rect.Width, 26), context);
            description.Arrange((rect.X, rect.Y + 26, rect.Width, descriptionHeight), context);
            cards.Arrange((rect.X, rect.Y + 26 + descriptionHeight + 18, rect.Width, cardsHeight), context);
        }
    }

    internal sealed class CardGrid : FlexBox
    {
        private readonly SampleCard[] samples;
        public NFloat MinimumCardWidth { get; set; } = 280;
        public bool FillRow { get; set; } = true;

        public CardGrid(params SampleCard[] samples)
        {
            this.samples = samples;
            FlexWrap = Wrap.Wrap;
            FlexAlignItems = AlignItems.Stretch;
            FlexAlignContent = AlignContent.FlexStart;
            ColumnGap = RowGap = 16;
            foreach (var card in samples)
            {
                card[Shrink] = 0;
                Add(card);
            }
        }

        protected override Size MeasureCore(Size available, IMeasureContext context)
        {
            var columns = NFloat.Max(1, NFloat.Floor((available.Width + 16) / (MinimumCardWidth + 16)));
            if (FillRow) columns = NFloat.Min(NFloat.Max(1, samples.Length), columns);
            var cardWidth = NFloat.Max(1, (available.Width - (columns - 1) * 16) / columns);
            foreach (var card in samples)
            {
                card.PreferredWidth = cardWidth;
                card[FlexBox.Basis] = cardWidth;
            }
            return base.MeasureCore(available, context);
        }
    }

    internal sealed class SampleCard : ViewCollection
    {
        private readonly Label title;
        private readonly Paragraph description, code;
        private readonly View drawing;
        private readonly NFloat previewHeight;
        private NFloat titleHeight, descriptionHeight, codeHeight;
        public NFloat PreferredWidth { get; set; } = 280;

        public SampleCard(string key, string name, string copy, string source, View example, NFloat previewHeight = default)
        {
            Id = key;
            this.previewHeight = previewHeight == 0 ? 160 : previewHeight;
            Add(drawing = example);
            Add(title = Text(name, 14, DesktopStyle.Ink, FontWeight.SemiBold));
            Add(description = new Paragraph(copy, 12, 18, DesktopStyle.Muted));
            Add(code = new Paragraph(FormatCode(source), 11, 16, new Color(0x665582FF)));
        }

        protected override Size MeasureCore(Size available, IMeasureContext context)
        {
            var width = NFloat.Max(1, PreferredWidth - 32);
            drawing.Measure((width - 8, previewHeight - 32), context);
            titleHeight = NFloat.Ceiling(title.Measure((width, NFloat.PositiveInfinity), context).Height);
            descriptionHeight = description.Measure((width, NFloat.PositiveInfinity), context).Height;
            codeHeight = code.Measure((width, NFloat.PositiveInfinity), context).Height;
            return (PreferredWidth, previewHeight + 14 + titleHeight + 6 + descriptionHeight + 10 + codeHeight + 14);
        }

        protected override void ArrangeCore(Rect rect, IMeasureContext context)
        {
            drawing.Arrange((rect.X + 20, rect.Y + 20, NFloat.Max(1, rect.Width - 40), previewHeight - 32), context);
            var captionY = rect.Y + previewHeight + 14;
            title.Arrange((rect.X + 16, captionY, rect.Width - 32, titleHeight), context);
            captionY += titleHeight + 6;
            description.Arrange((rect.X + 16, captionY, rect.Width - 32, descriptionHeight), context);
            captionY += descriptionHeight + 10;
            code.Arrange((rect.X + 16, captionY, rect.Width - 32, codeHeight), context);
        }

        protected override void RenderCore(IContext context)
        {
            context.Save();
            context.BeginPath(); context.RoundRect(Frame, 10); context.Clip();
            context.SetFill(Colors.White); context.FillRect(Frame);
            context.SetFill(new Color(0xF7F8FBFF));
            context.FillRect((Frame.X, Frame.Y, Frame.Width, previewHeight));
            base.RenderCore(context);
            context.Restore();
            context.BeginPath(); context.RoundRect((Frame.X + 0.5f, Frame.Y + 0.5f, Frame.Width - 1, Frame.Height - 1), 10);
            context.SetStroke(DesktopStyle.Line); context.LineWidth = 1; context.Stroke();
        }

        private static string FormatCode(string source)
        {
            // Mobile captions break long argument lists manually. Let the desktop
            // width wrap those calls, while keeping separate statements on new lines.
            var statements = new List<string>();
            var statement = "";
            foreach (var line in source.Split('\n'))
            {
                statement += (statement.Length == 0 ? "" : " ") + line.Trim();
                if (!statement.EndsWith(';')) continue;
                statements.Add(statement);
                statement = "";
            }
            if (statement.Length > 0) statements.Add(statement);
            return string.Join('\n', statements);
        }
    }

    internal static Label Text(string text, NFloat size, Color color, FontWeight weight, Frame margin = default) =>
        new() { Text = text, FontFamily = "Inter", FontSize = size, TextColor = color, FontWeight = weight, Margin = margin };

    /// <summary>Small wrapped captions, measured once per layout width.</summary>
    internal sealed class Paragraph(string text, NFloat fontSize, NFloat lineHeight, Color color) : View
    {
        private readonly List<string> lines = [];

        protected override Size MeasureCore(Size available, IMeasureContext context)
        {
            context.SetFont(new Font(fontSize, "Inter"));
            lines.Clear();
            foreach (var paragraph in text.Split('\n'))
            {
                var line = "";
                foreach (var word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    var candidate = line.Length == 0 ? word : line + " " + word;
                    if (line.Length > 0 && context.MeasureText(candidate).Size.Width > available.Width)
                    {
                        lines.Add(line);
                        line = word;
                    }
                    else line = candidate;
                }
                lines.Add(line);
            }
            return (available.Width, lines.Count * lineHeight);
        }

        protected override void RenderCore(IContext context)
        {
            context.Save();
            context.BeginPath(); context.Rect(Frame); context.Clip();
            for (var i = 0; i < lines.Count; i++)
                DesktopStyle.Text(context, lines[i], (Frame.X, Frame.Y + i * lineHeight), fontSize, color);
            context.Restore();
        }
    }
    internal sealed class FittedDrawing : ViewCollection
    {
        private readonly ICanvasDrawingExample artwork;
        private readonly TransformView drawing;

        public FittedDrawing(View example)
        {
            artwork = (ICanvasDrawingExample)example;
            Add(drawing = new TransformView { Content = example });
        }

        protected override Size MeasureCore(Size available, IMeasureContext context)
        {
            drawing.Measure((600, 300), context);
            return available;
        }

        protected override void ArrangeCore(Rect rect, IMeasureContext context)
        {
            var bounds = artwork.GetArtworkBounds(context);
            var scale = NFloat.Max(0.001f, NFloat.Min(rect.Width / bounds.Width, rect.Height / bounds.Height));
            drawing.Arrange((0, 0, 600, 300), context);
            drawing.Transform = new AffineTransform(scale, 0, 0, scale,
                rect.Center.X - bounds.Center.X * scale, rect.Center.Y - bounds.Center.Y * scale);
        }
    }

}
