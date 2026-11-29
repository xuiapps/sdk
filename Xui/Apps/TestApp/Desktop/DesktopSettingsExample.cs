using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using NFloat = System.Runtime.InteropServices.NFloat;
using static Xui.Apps.TestApp.Desktop.DesktopGallery;

namespace Xui.Apps.TestApp.Desktop;

internal sealed class DesktopSettingsExample : Example, IDesktopFullPage
{
    public DesktopSettingsExample()
    {
        Title = "Settings";
        Content = new DesktopCenteredContent("GALLERY PREFERENCES", "Settings", "Choose which features appear in the gallery.",
            new DeveloperOption(), "DesktopSettingsScroll", 520);
    }

    private sealed class DeveloperOption : DesktopNavButton
    {
        private readonly Label heading = DesktopGallery.Text("Developer features", 14, DesktopStyle.Ink, FontWeight.SemiBold);
        private readonly Paragraph description = new(
            "Show Developer Examples: text layout, nested stacks, alignment, layers and device demos. Also enable preview controls in examples.",
            12, 18, DesktopStyle.Muted);
        private ExampleSettings? settings;
        private NFloat headingHeight, descriptionHeight;

        public DeveloperOption()
        {
            Id = "DeveloperFeaturesToggle";
            MinimumHeight = 0;
            MaximumHeight = NFloat.PositiveInfinity;
            AddProtectedChild(heading);
            AddProtectedChild(description);
            Clicked = () =>
            {
                if (settings is not null) settings.ShowDeveloperFeatures = !settings.ShowDeveloperFeatures;
            };
        }

        public override int Count => 2;
        public override View this[int index] => index switch
        {
            0 => heading, 1 => description, _ => throw new IndexOutOfRangeException(),
        };

        protected override void OnActivate()
        {
            base.OnActivate();
            settings = GetService(typeof(ExampleSettings)) as ExampleSettings;
            if (settings is not null) settings.Changed += Sync;
            Sync();
        }

        protected override void OnDeactivate()
        {
            if (settings is not null) settings.Changed -= Sync;
            settings = null;
            base.OnDeactivate();
        }

        private void Sync() => IsSelected = settings?.ShowDeveloperFeatures ?? false;

        protected override Size MeasureCore(Size available, IMeasureContext context)
        {
            var width = NFloat.Max(1, available.Width - 74);
            headingHeight = heading.Measure((width, NFloat.PositiveInfinity), context).Height;
            descriptionHeight = description.Measure((width, NFloat.PositiveInfinity), context).Height;
            return (available.Width, 40 + headingHeight + 8 + descriptionHeight);
        }

        protected override void ArrangeCore(Rect rect, IMeasureContext context)
        {
            heading.Arrange((rect.X + 54, rect.Y + 20, rect.Width - 74, headingHeight), context);
            description.Arrange((rect.X + 54, rect.Y + 28 + headingHeight, rect.Width - 74, descriptionHeight), context);
        }

        protected override void RenderCore(IContext context)
        {
            base.RenderCore(context);
            context.BeginPath(); context.RoundRect(Frame.Expand(-0.5f), 8);
            context.SetStroke(DesktopStyle.Line); context.LineWidth = 1; context.Stroke();
            var box = new Rect(Frame.X + 20, Frame.Y + 20, 18, 18);
            context.BeginPath(); context.RoundRect(box, 4);
            context.SetFill(IsSelected ? DesktopStyle.Accent : Colors.White); context.Fill();
            context.SetStroke(IsSelected ? DesktopStyle.Accent : DesktopStyle.Muted); context.LineWidth = 1; context.Stroke();
            if (IsSelected)
            {
                context.BeginPath(); context.MoveTo((box.X + 4, box.Y + 9));
                context.LineTo((box.X + 8, box.Y + 13)); context.LineTo((box.X + 14, box.Y + 5));
                context.SetStroke(Colors.White); context.LineWidth = 2;
                context.LineCap = LineCap.Round; context.LineJoin = LineJoin.Round; context.Stroke();
            }
            RenderChild(context, heading);
            RenderChild(context, description);
        }
    }
}
