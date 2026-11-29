using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using NFloat = System.Runtime.InteropServices.NFloat;

namespace Xui.Apps.TestApp.Desktop;

/// <summary>The complete gallery catalog in a single scrolling document.</summary>
internal sealed class DesktopOverview : ScrollView, IDesktopFullPage
{
    private readonly VerticalStack categories = new();
    private readonly Action<string> navigate;
    private DesktopDemo[] demos = [];

    public DesktopOverview(Action<string> navigate, Action settings)
    {
        this.navigate = navigate;
        Id = "DesktopOverview";
        ScrollbarEndInset = 0;
        Content = new VerticalStack
        {
            Margin = (28, 28, 40, 28),
            Content =
            [
                new DesktopGallery.Introduction("THE GALLERY", "Built with Xui",
                    "One framework. A collection of possibilities. Explore them live."),
                new Hero { Id = "Overview.Hero", Margin = (0, 0, 36, 0) },
                categories,
                new DesktopNavButton
                {
                    Id = "Overview.Settings", Text = "Settings", Icon = MobileDemoIcon.Settings,
                    IsMuted = true, Clicked = settings, HorizontalAlignment = HorizontalAlignment.Left,
                    Margin = (4, 0, 0, 0),
                },
            ],
        };
    }

    internal void UpdateDemos(DesktopDemo[] visible)
    {
        if (demos.SequenceEqual(visible)) return;
        demos = visible;
        categories.Clear();
        foreach (var group in demos.GroupBy(demo => demo.Group))
            categories.Add(new Category(group.Key, group.ToArray(), navigate) { Margin = (0, 0, 32, 0) });
    }

    private sealed class Hero : ViewCollection
    {
        private readonly VerticalStack copy;
        private IImage? artwork;
        private bool wide;
        private NFloat copyHeight;

        public Hero()
        {
            Add(copy = new VerticalStack
            {
                Content =
                [
                    DesktopGallery.Text("NATIVE BY DESIGN", 10, DesktopStyle.Accent, FontWeight.SemiBold, (0, 0, 12, 0)),
                    DesktopGallery.Text("One codebase.", 24, DesktopStyle.Ink, FontWeight.SemiBold),
                    DesktopGallery.Text("Every screen.", 24, DesktopStyle.Ink, FontWeight.SemiBold, (0, 0, 12, 0)),
                    new DesktopGallery.Paragraph("Build native interfaces in C#. Draw, compose and interact with the same APIs across desktop, mobile and the Web.",
                        13, 20, DesktopStyle.Muted),
                ],
            });
        }

        protected override void OnActivate()
        {
            base.OnActivate();
            artwork = GetService(typeof(IImage)) as IImage;
            artwork?.Load("asset://Desktop/GalleryHero.png");
        }

        protected override void OnDeactivate()
        {
            artwork = null;
            base.OnDeactivate();
        }

        protected override Size MeasureCore(Size available, IMeasureContext context)
        {
            wide = available.Width >= 760;
            copyHeight = copy.Measure((wide ? available.Width - 392 : NFloat.Max(1, available.Width - 48), NFloat.PositiveInfinity), context).Height;
            return (available.Width, wide ? NFloat.Max(240, copyHeight + 48) : copyHeight + 252);
        }

        protected override void ArrangeCore(Rect rect, IMeasureContext context) => copy.Arrange(
            (rect.X + 24, wide ? rect.Center.Y - copyHeight / 2 : rect.Y + 24,
                wide ? rect.Width - 392 : NFloat.Max(1, rect.Width - 48), copyHeight), context);

        protected override void RenderCore(IContext context)
        {
            context.Save();
            context.BeginPath(); context.RoundRect(Frame, 12); context.Clip();
            context.SetFill(Colors.White); context.FillRect(Frame);
            if (artwork is not null)
            {
                // The website PNG has generous social-preview margins; frame its existing artwork here.
                var width = wide ? (NFloat)270 : NFloat.Min(244, Frame.Width - 48);
                var height = width * 490 / 720;
                var dest = new Rect(wide ? Frame.Right - 179 - width / 2 : Frame.Center.X - width / 2,
                    wide ? Frame.Center.Y - height / 2 : Frame.Bottom - height - 20, width, height);
                context.DrawImage(artwork, new Rect(240, 24, 720, 490), dest, 1);
            }
            base.RenderCore(context);
            context.Restore();
            context.BeginPath(); context.RoundRect((Frame.X + .5f, Frame.Y + .5f, Frame.Width - 1, Frame.Height - 1), 12);
            context.SetStroke(DesktopStyle.Line); context.LineWidth = 1; context.Stroke();
        }
    }

    private sealed class Category : ViewCollection
    {
        private readonly Label heading;
        private readonly Feature[] cards;
        private int columns;
        private NFloat cardWidth;
        private const int CardHeight = 180, Gap = 16, HeadingHeight = 40;

        public Category(string title, DesktopDemo[] demos, Action<string> navigate)
        {
            Id = "Overview.Category." + title;
            Add(heading = DesktopGallery.Text(title, 14, DesktopStyle.Ink, FontWeight.SemiBold));
            cards = demos.Select(demo => new Feature(demo)
            {
                Id = "Featured." + demo.Id, Clicked = () => navigate(demo.Id),
                MinimumHeight = CardHeight, MaximumHeight = CardHeight,
            }).ToArray();
            foreach (var card in cards) Add(card);
        }

        protected override Size MeasureCore(Size available, IMeasureContext context)
        {
            columns = Math.Clamp((int)NFloat.Floor((available.Width + Gap) / (280 + Gap)), 1, 3);
            cardWidth = NFloat.Max(1, (available.Width - (columns - 1) * Gap) / columns);
            heading.Measure((available.Width, HeadingHeight), context);
            foreach (var card in cards) card.Measure((cardWidth, CardHeight), context);
            var rows = (cards.Length + columns - 1) / columns;
            return (available.Width, HeadingHeight + rows * (CardHeight + Gap) - Gap);
        }

        protected override void ArrangeCore(Rect rect, IMeasureContext context)
        {
            heading.Arrange((rect.X, rect.Y, rect.Width, 20), context);
            for (var i = 0; i < cards.Length; i++)
                cards[i].Arrange((rect.X + i % columns * (cardWidth + Gap),
                    rect.Y + HeadingHeight + i / columns * (CardHeight + Gap), cardWidth, CardHeight), context);
        }
    }

    private sealed class Feature : DesktopNavButton
    {
        private readonly DesktopDemo demo;
        private readonly DesktopGallery.Paragraph description;

        public Feature(DesktopDemo demo)
        {
            this.demo = demo;
            Text = "";
            AddProtectedChild(description = new DesktopGallery.Paragraph(demo.Description, 12, 18, DesktopStyle.Muted));
        }

        public override int Count => 1;
        public override View this[int index] => index == 0 ? description : throw new IndexOutOfRangeException();
        protected override NFloat StateCornerRadius => 12;

        protected override Size MeasureCore(Size available, IMeasureContext context)
        {
            description.Measure((NFloat.Max(1, available.Width - 36), 72), context);
            return (available.Width, 180);
        }

        protected override void ArrangeCore(Rect rect, IMeasureContext context) =>
            description.Arrange((rect.X + 18, rect.Y + 62, NFloat.Max(1, rect.Width - 36), 72), context);

        protected override void RenderCore(IContext context)
        {
            DesktopStyle.Surface(context, Frame, DesktopStyle.Canvas);
            base.RenderCore(context);
            context.Save();
            context.Translate((Frame.X + 18, Frame.Y + 18)); context.Scale((.8f, .8f));
            MobileDemoIcons.Draw(context, (0, 0), demo.Icon);
            context.Restore();
            DesktopStyle.Text(context, demo.Title, (Frame.X + 54, Frame.Y + 23), 16, weight: FontWeight.SemiBold);
            RenderChild(context, description);
            DesktopStyle.Text(context, "Explore  →", (Frame.X + 18, Frame.Bottom - 30), 12, DesktopStyle.Accent, FontWeight.SemiBold);
        }
    }
}
