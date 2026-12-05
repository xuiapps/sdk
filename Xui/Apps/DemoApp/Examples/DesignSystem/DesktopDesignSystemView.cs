using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Core.UI.Layout;
using Xui.ToolKit.UI.Design;
using static Xui.Core.UI.Layout.Grid;
using static Xui.Core.UI.Layout.Grid.TrackSize;
using NFloat = System.Runtime.InteropServices.NFloat;

namespace Xui.Apps.DemoApp.Examples.DesignSystem;

/// <summary>Live preview with a compact inspector, using the phone editor's segmented controls.</summary>
internal sealed class DesktopDesignSystemView : ViewCollection
{
    private readonly ScrollView page;
    private readonly Workspace workspace;

    public DesktopDesignSystemView()
    {
        Id = "DesignSystem.Desktop";
        workspace = new Workspace();
        Add(page = new ScrollView { Id = "DesignSystem.PageScroll", ScrollbarEndInset = 0, Content = workspace });
    }

    protected override Size MeasureCore(Size available, IMeasureContext context)
    {
        workspace.ViewportHeight = available.Height;
        page.Measure(available, context);
        return available;
    }

    protected override void ArrangeCore(Rect rect, IMeasureContext context) => page.Arrange(rect, context);

    private sealed class Workspace : ViewCollection
    {
        private readonly Grid preview;
        private readonly ScrollView options;
        private bool wide;
        private NFloat previewWidth, previewHeight, optionsHeight;
        private NFloat viewportHeight;
        public NFloat ViewportHeight
        {
            get => viewportHeight;
            set { if (viewportHeight == value) return; viewportHeight = value; Invalidate(); }
        }

        public Workspace()
        {
            Add(preview = new Grid
            {
                Id = "DesignSystem.Preview",
                TemplateColumns = [Fr(1)], TemplateRows = [Px(48), Fr(1), Px(32)], RowGap = 8,
                Content =
                [
                    new DesignSystemBar("Widget Preview", 16) { Id = "DesignSystem.PreviewHeader", [RowStart] = 1 },
                    new ScrollView
                    {
                        Id = "DesignSystem.PreviewScroll", ScrollbarEndInset = 0, [RowStart] = 2,
                        Content = new WidgetPreviewPanel(),
                    },
                    new DesignSystemBar("Xui Design System", 11) { Id = "DesignSystem.PreviewFooter", [RowStart] = 3 },
                ],
            });
            Add(options = new ScrollView
            {
                Id = "DesignSystem.OptionsScroll", ScrollbarEndInset = 0,
                Content = new VerticalStack
                {
                    Margin = (0, 12, 16, 20),
                    Content =
                    [
                        Heading("Options", 18),
                        new Label { Text = "Changes appear in the preview.", FontSize = 12,
                            TextColor = new Color(0x777181FF), Margin = (4, 0, 20, 0) },
                        Heading("Color & Shade"),
                        new ColorWheelView { Id = "DesignSystem.Hue", MaximumWidth = 176, MaximumHeight = 176,
                            HorizontalAlignment = HorizontalAlignment.Center, Margin = (8, 0, 16, 0) },
                        Group("Harmony", new MobilePresetGrid(MobilePresetVisual.Harmony, [
                                ("Pair", e => e.Harmony == ColorHarmony.Complementary, e => e.SetHarmony(ColorHarmony.Complementary)),
                                ("Nearby", e => e.Harmony == ColorHarmony.Analogous, e => e.SetHarmony(ColorHarmony.Analogous)),
                                ("Split", e => e.Harmony == ColorHarmony.SplitComplementary, e => e.SetHarmony(ColorHarmony.SplitComplementary)),
                                ("Triad", e => e.Harmony == ColorHarmony.Triadic, e => e.SetHarmony(ColorHarmony.Triadic)),
                                ("Tetrad", e => e.Harmony == ColorHarmony.Tetradic, e => e.SetHarmony(ColorHarmony.Tetradic)),
                            ]) { Id = "DesignSystem.Harmony" }),
                        Group("Surfaces", new MobilePresetGrid(MobilePresetVisual.SurfaceStyle, [
                                ("Mono", e => e.NeutralStyle == NeutralStyle.Monochrome, e => e.SetNeutralStyle(NeutralStyle.Monochrome)),
                                ("2nd\napp", e => e.NeutralStyle == NeutralStyle.SecondaryApp, e => e.SetNeutralStyle(NeutralStyle.SecondaryApp)),
                                ("2nd\ncard", e => e.NeutralStyle == NeutralStyle.SecondarySurface, e => e.SetNeutralStyle(NeutralStyle.SecondarySurface)),
                                ("3rd\napp", e => e.NeutralStyle == NeutralStyle.TertiaryApp, e => e.SetNeutralStyle(NeutralStyle.TertiaryApp)),
                                ("3rd\ncard", e => e.NeutralStyle == NeutralStyle.TertiarySurface, e => e.SetNeutralStyle(NeutralStyle.TertiarySurface)),
                            ]) { Id = "DesignSystem.Surface" }),
                        Group("Shape", new MobilePresetGrid(MobilePresetVisual.Shape, [
                                ("Square", e => e.ShapePreset == ShapePreset.Square, e => e.SetShapePreset(ShapePreset.Square)),
                                ("Subtle", e => e.ShapePreset == ShapePreset.Desktop, e => e.SetShapePreset(ShapePreset.Desktop)),
                                ("Round", e => e.ShapePreset == ShapePreset.Rounded, e => e.SetShapePreset(ShapePreset.Rounded)),
                                ("Pill", e => e.ShapePreset == ShapePreset.RoundedPill, e => e.SetShapePreset(ShapePreset.RoundedPill)),
                                ("Soft", e => e.ShapePreset == ShapePreset.Soft, e => e.SetShapePreset(ShapePreset.Soft)),
                            ]) { Id = "DesignSystem.Shape" }),
                        Group("Density", new MobilePresetGrid(MobilePresetVisual.Sizing, [
                                ("Desktop", e => e.SizingPreset == SizingPreset.Desktop, e => e.SetSizingPreset(SizingPreset.Desktop)),
                                ("Touch", e => e.SizingPreset == SizingPreset.TouchEnabled, e => e.SetSizingPreset(SizingPreset.TouchEnabled)),
                                ("Mobile", e => e.SizingPreset == SizingPreset.Mobile, e => e.SetSizingPreset(SizingPreset.Mobile)),
                            ]) { Id = "DesignSystem.Sizing" }),
                        Group("Motion", new MobilePresetGrid(MobilePresetVisual.Motion, [
                                ("None", e => e.MotionPreset == MotionPreset.None, e => e.SetMotionPreset(MotionPreset.None)),
                                ("Quick", e => e.MotionPreset == MotionPreset.Short, e => e.SetMotionPreset(MotionPreset.Short)),
                                ("Natural", e => e.MotionPreset == MotionPreset.Normal, e => e.SetMotionPreset(MotionPreset.Normal)),
                                ("Relaxed", e => e.MotionPreset == MotionPreset.Long, e => e.SetMotionPreset(MotionPreset.Long)),
                            ]) { Id = "DesignSystem.Motion" }),
                    ],
                },
            });
        }

        protected override Size MeasureCore(Size available, IMeasureContext context)
        {
            wide = available.Width >= 760;
            previewWidth = wide ? available.Width - 364 : available.Width;
            previewHeight = wide ? ViewportHeight : 600;
            preview.Measure((previewWidth, previewHeight), context);
            optionsHeight = options.Measure((wide ? 340 : available.Width,
                wide ? ViewportHeight : NFloat.PositiveInfinity), context).Height;
            return (available.Width, wide ? ViewportHeight : previewHeight + 28 + optionsHeight);
        }

        protected override void ArrangeCore(Rect rect, IMeasureContext context)
        {
            preview.Arrange((rect.X, rect.Y, previewWidth, previewHeight), context);
            options.Arrange(wide
                ? new Rect(rect.X + previewWidth + 24, rect.Y, 340, optionsHeight)
                : new Rect(rect.X, rect.Y + previewHeight + 28, rect.Width, optionsHeight), context);
        }

        protected override void RenderCore(IContext context)
        {
            if (wide)
            {
                context.SetFill(new Color(0xE9E5EEFF));
                context.FillRect((options.Frame.X, Frame.Y, 1, previewHeight));
            }
            base.RenderCore(context);
        }

        private static Label Heading(string text, NFloat size = default) => new()
        {
            Text = text, FontSize = size == 0 ? 12 : size, FontWeight = FontWeight.SemiBold,
            TextColor = new Color(0x302B3CFF),
        };

        private static VerticalStack Group(string title, View control) => new()
        {
            Margin = (0, 0, 20, 0),
            Content = [new Label { Text = title, FontSize = 12, FontWeight = FontWeight.SemiBold,
                TextColor = new Color(0x302B3CFF), Margin = (0, 0, 8, 0) }, control],
        };
    }
}
