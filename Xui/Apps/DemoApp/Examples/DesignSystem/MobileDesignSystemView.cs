using Xui.Core.Animation;
using Xui.Core.Canvas;
using Xui.Core.Canvas.Composition.Graphics;
using Xui.Core.DI;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Core.UI.Input;
using Xui.ToolKit.UI.Design;
using Xui.ToolKit.UI.Mobile.Navigation;
using Xui.ToolKit.UI.Widgets;
using NFloat = System.Runtime.InteropServices.NFloat;

namespace Xui.Apps.DemoApp.Examples.DesignSystem;

/// <summary>Phone palette editor and live UI preview, with independent retained scroll positions.</summary>
internal sealed class MobileDesignSystemView : TabViewBase
{
    private readonly DemoScroll palettePage;
    private readonly DemoScroll previewPage;
    private readonly MobileDesignSystemToolbar toolbar;
    private IDesignSystem? design;

    public MobileDesignSystemView()
    {
        Id = "DesignSystem.Mobile";
        palettePage = CreatePalettePage();
        previewPage = CreatePreviewPage();
        previewPage.InputEnabled = false;
        toolbar = new MobileDesignSystemToolbar(SelectTab) { Id = "DesignSystem.Tabs" };
        AddProtectedChild(palettePage);
        AddProtectedChild(previewPage);
        AddProtectedChild(toolbar);
    }

    // Both pages belong to the tree throughout, so token notifications and lifecycle stay intact.
    public override int Count => 3;
    public override View this[int index] => index switch
    {
        0 => palettePage, 1 => previewPage, 2 => toolbar,
        _ => throw new IndexOutOfRangeException(),
    };

    protected override void OnActivate()
    {
        base.OnActivate();
        design = GetService(typeof(IDesignSystem)) as IDesignSystem;
        if (design is not null) design.Changed += TokensChanged;
    }

    protected override void OnDeactivate()
    {
        if (design is not null) design.Changed -= TokensChanged;
        design = null;
        base.OnDeactivate();
    }

    private void TokensChanged(DesignSystemChange changes)
    {
        InvalidateRender();
    }

    protected override Size MeasureCore(Size available, IMeasureContext context)
    {
        var toolbarSize = toolbar.Measure((available.Width - 40, available.Height), context);
        // The viewport extends behind the glass; trailing content can scroll clear of it.
        SetTrailingSpace(palettePage, toolbarSize.Height + 36);
        SetTrailingSpace(previewPage, toolbarSize.Height + 36);
        palettePage.Measure(available, context);
        previewPage.Measure(available, context);
        return available;
    }

    private static void SetTrailingSpace(DemoScroll page, NFloat bottom)
    {
        if (page.Content is { } content && content.Margin.Bottom != bottom)
        {
            var margin = content.Margin;
            margin.Bottom = bottom;
            content.Margin = margin;
        }
    }

    protected override void ArrangeCore(Rect rect, IMeasureContext context)
    {
        var toolbarSize = toolbar.Measure((rect.Width - 40, rect.Height), context);
        var page = rect;
        palettePage.Arrange(page, context);
        previewPage.Arrange(page, context);
        toolbar.Arrange((rect.X + 20, rect.Bottom - toolbarSize.Height - 12, rect.Width - 40, toolbarSize.Height), context);
    }

    private Rect BackdropBounds => this.TryFindParent<RootView>(out var root)
        ? new Rect(Frame.X, root.Window.DisplayArea.Top, Frame.Width, root.Window.DisplayArea.Bottom - root.Window.DisplayArea.Top)
        : Frame;

    private readonly object pagesGroupKey = new();
    protected override void RenderCore(IContext context)
    {
        using (var pages = context.Group(new GroupOptions
        { Key = pagesGroupKey, ViewBacking = true, Bounds = BackdropBounds, ClipToBounds = true,
            Background = design?.Colors.Application.Background ?? Colors.White }))
        {
            if (pages.NeedsRedraw)
            {
                if (IsMoving)
                {
                    RenderPageGroup(context, palettePage, -PagePosition * Frame.Width);
                    RenderPageGroup(context, previewPage, (1 - PagePosition) * Frame.Width);
                }
                else RenderPageGroup(context, SelectedIndex == 0 ? palettePage : previewPage, 0);
            }
        }
        using var glass = context.Group(new GroupOptions
        {
            Key = toolbar, ViewBacking = true, Bounds = toolbar.Frame, CornerRadius = toolbar.SurfaceRadius,
            Backdrop = BackdropMaterial.LiquidGlass, Shadow = new OutlineShadow(new Color(0,0,0,(NFloat).12), 12, (0,4)),
            HasUpdates = toolbar.RequiresRender(context)
        });
        if (glass.NeedsRedraw) RenderChild(context, toolbar);
    }

    private void RenderPageGroup(IContext context, View page, NFloat offset)
    {
        using var group = context.Group(new GroupOptions
        {
            Key = page, ViewBacking = true, Bounds = page.Frame, Transform = AffineTransform.Translate((offset,0)),
            HasUpdates = page.RequiresRender(context)
        });
        if (group.NeedsRedraw) RenderChild(context, page, BackdropBounds);
    }

    public override int TabCount => 2;

    protected override bool IsSwipeArea(Point point) =>
        palettePage.Frame.Contains(point) && !toolbar.Frame.Contains(point);

    protected override void AnimatePages(TimeSpan previous, TimeSpan current)
    {
        if (IsMoving || SelectedIndex == 0) palettePage.Animate(previous, current);
        if (IsMoving || SelectedIndex == 1) previewPage.Animate(previous, current);
        toolbar.Animate(previous, current);
    }

    protected override void OnMotionChanged(bool moving)
    {
        palettePage.InputEnabled = !moving && SelectedIndex == 0;
        previewPage.InputEnabled = !moving && SelectedIndex == 1;
    }

    protected override void OnTabSelected(int index)
    {
        toolbar.SelectedPage = index;
        toolbar.RefreshSelection();
    }

    protected override void OnPositionChanged(NFloat value)
    {
        toolbar.PagePosition = value;
        toolbar.InvalidateRender();
    }

    private static DemoScroll CreatePalettePage() => new()
    {
        Id = "DesignSystem.PaletteScroll",
        Content = new MobileSurfaceStack
        {
            Margin = new Frame { Top = 20, Right = 16, Bottom = 24, Left = 16 },
            Content =
            [
                Copy("MAKE IT YOURS", accent: true, alignWithCardContent: true),
                Copy("One system. Your style.", heading: true, alignWithCardContent: true),
                Copy("Tune the palette. See every detail respond.", alignWithCardContent: true),
                Section("Palette", "Color & surfaces", "Choose a hue on the ring. Mix light and shade inside.",
                    new ColorWheelView
                    {
                        Id = "DesignSystem.Hue", HorizontalAlignment = HorizontalAlignment.Center,
                        Margin = new Frame { Top = 8, Bottom = 16 },
                    },
                    new MobilePresetGrid(MobilePresetVisual.Harmony, [
                        ("Pair", e => e.Harmony == ColorHarmony.Complementary, e => e.SetHarmony(ColorHarmony.Complementary)),
                        ("Nearby", e => e.Harmony == ColorHarmony.Analogous, e => e.SetHarmony(ColorHarmony.Analogous)),
                        ("Split", e => e.Harmony == ColorHarmony.SplitComplementary, e => e.SetHarmony(ColorHarmony.SplitComplementary)),
                        ("Triad", e => e.Harmony == ColorHarmony.Triadic, e => e.SetHarmony(ColorHarmony.Triadic)),
                        ("Tetrad", e => e.Harmony == ColorHarmony.Tetradic, e => e.SetHarmony(ColorHarmony.Tetradic)),
                    ]) { Id = "DesignSystem.Harmony" },
                    Subheading("Surfaces"),
                    Copy("Let accent colors flow into the background."),
                    new MobilePresetGrid(MobilePresetVisual.SurfaceStyle, [
                        ("Mono", e => e.NeutralStyle == NeutralStyle.Monochrome, e => e.SetNeutralStyle(NeutralStyle.Monochrome)),
                        ("2nd\napp", e => e.NeutralStyle == NeutralStyle.SecondaryApp, e => e.SetNeutralStyle(NeutralStyle.SecondaryApp)),
                        ("2nd\ncard", e => e.NeutralStyle == NeutralStyle.SecondarySurface, e => e.SetNeutralStyle(NeutralStyle.SecondarySurface)),
                        ("3rd\napp", e => e.NeutralStyle == NeutralStyle.TertiaryApp, e => e.SetNeutralStyle(NeutralStyle.TertiaryApp)),
                        ("3rd\ncard", e => e.NeutralStyle == NeutralStyle.TertiarySurface, e => e.SetNeutralStyle(NeutralStyle.TertiarySurface)),
                    ]) { Id = "DesignSystem.Surface" }),
                Section("Shape", "Shape & density", "Crisp corners or a softer silhouette.",
                    new MobilePresetGrid(MobilePresetVisual.Shape, [
                        ("Square", e => e.ShapePreset == ShapePreset.Square, e => e.SetShapePreset(ShapePreset.Square)),
                        ("Subtle", e => e.ShapePreset == ShapePreset.Desktop, e => e.SetShapePreset(ShapePreset.Desktop)),
                        ("Round", e => e.ShapePreset == ShapePreset.Rounded, e => e.SetShapePreset(ShapePreset.Rounded)),
                        ("Pill", e => e.ShapePreset == ShapePreset.RoundedPill, e => e.SetShapePreset(ShapePreset.RoundedPill)),
                        ("Soft", e => e.ShapePreset == ShapePreset.Soft, e => e.SetShapePreset(ShapePreset.Soft)),
                    ]) { Id = "DesignSystem.Shape" },
                    Subheading("Density"),
                    Copy("Choose how much room controls have."),
                    new MobilePresetGrid(MobilePresetVisual.Sizing, [
                        ("Desktop", e => e.SizingPreset == SizingPreset.Desktop, e => e.SetSizingPreset(SizingPreset.Desktop)),
                        ("Touch", e => e.SizingPreset == SizingPreset.TouchEnabled, e => e.SetSizingPreset(SizingPreset.TouchEnabled)),
                        ("Mobile", e => e.SizingPreset == SizingPreset.Mobile, e => e.SetSizingPreset(SizingPreset.Mobile)),
                    ]) { Id = "DesignSystem.Sizing" }),
                Section("Motion", "Motion", "Try your timing in the Preview tab.",
                    new MobilePresetGrid(MobilePresetVisual.Motion, [
                        ("None", e => e.MotionPreset == MotionPreset.None, e => e.SetMotionPreset(MotionPreset.None)),
                        ("Quick", e => e.MotionPreset == MotionPreset.Short, e => e.SetMotionPreset(MotionPreset.Short)),
                        ("Natural", e => e.MotionPreset == MotionPreset.Normal, e => e.SetMotionPreset(MotionPreset.Normal)),
                        ("Relaxed", e => e.MotionPreset == MotionPreset.Long, e => e.SetMotionPreset(MotionPreset.Long)),
                    ]) { Id = "DesignSystem.Motion" }),
            ],
        },
    };

    private static DemoScroll CreatePreviewPage()
    {
        var status = Copy("Ready when you are.");
        status.Id = "DesignSystem.ActionStatus";
        return new DemoScroll
        {
            Id = "DesignSystem.PreviewScroll",
            Content = new MobileSurfaceStack
            {
                Margin = new Frame { Top = 20, Right = 16, Bottom = 24, Left = 16 },
                Content =
                [
                    Copy("LIVE PREVIEW", accent: true, alignWithCardContent: true),
                    Copy("Your style, in action.", heading: true, alignWithCardContent: true),
                    Copy("Real controls. One shared set of tokens.", alignWithCardContent: true),
                    Panel("Hero", "Weekend edition", new MobileDemoCard
                    {
                        Id = "DesignSystem.HeroCard", Role = ColorRole.Primary,
                        Content = new VerticalStack { Content = [
                            new DesignSystemLabel { Text = "Go somewhere new.", Heading = true, OnPrimary = true, Margin = new Frame { Bottom = 8 } },
                            new DesignSystemLabel { Text = "A little color goes a long way.", OnPrimary = true, Margin = new Frame { Bottom = 20 } },
                            new Button { Id = "DesignSystem.PrimaryAction", Text = "Plan a trip", HorizontalAlignment = HorizontalAlignment.Stretch,
                                Clicked = () => status.Text = "Your next adventure is planned." },
                        ] },
                    }),
                    Section("Actions", "Everyday actions", "Color, shape, and spacing follow your choices.",
                        new Button { Text = "Save for later", Variant = ButtonVariant.Outline, Role = ColorRole.Secondary,
                            HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Frame { Bottom = 12 }, Clicked = () => status.Text = "Saved for your next adventure." }, status),
                    Section("Controls", "Make yourself at home", "Small details make the interface feel yours.",
                        new ControlRow("Notifications", new Toggle { IsOn = true }),
                        new ControlRow("Travel reminders", new Checkbox { IsChecked = true })),
                    new MobileDemoExpander
                    {
                        Id = "DesignSystem.MotionPreview", Title = "A little more detail", IsExpanded = false, Margin = new Frame { Bottom = 16 },
                        Content = new VerticalStack { Content = [Copy("Open, close, and feel the selected timing."),
                            new Button { Text = "Explore more", HorizontalAlignment = HorizontalAlignment.Stretch }] },
                    },
                ],
            },
        };
    }

    private static DesignSystemLabel Copy(string text, bool heading = false, bool accent = false, bool alignWithCardContent = false) => new()
    { Text = text, Heading = heading, Accent = accent, AlignWithCardContent = alignWithCardContent,
        Margin = new Frame { Bottom = heading ? 8 : 12 } };

    private static DesignSystemLabel Subheading(string text) => new()
    {
        Text = text, Emphasized = true,
        Margin = new Frame { Top = 20, Bottom = 8 },
    };

    private static VerticalStack Section(string id, string title, string description, params View[] controls)
    {
        var content = new VerticalStack();
        content.Add(Copy(description));
        foreach (var control in controls) content.Add(control);
        return Panel(id, title, new MobileDemoCard { Id = "DesignSystem.Section." + id, Content = content });
    }

    private static VerticalStack Panel(string id, string title, Card card) => new()
    {
        Margin = new Frame { Bottom = 28 },
        Content =
        [
            new DesignSystemLabel
            {
                Id = "DesignSystem.Heading." + id, Text = title, SectionHeading = true,
            },
            card,
        ],
    };

    private sealed class DemoScroll : ScrollView
    {
        // These viewports end at flat header/footer chrome, not the device corners.
        // Content owns its spacing; the scrollbar spans the whole viewport.
        public DemoScroll() { ScrollbarEndInset = 0; UseCompositionGroup = true; ClipToViewport = false; }

        public bool InputEnabled { get; set; } = true;
        public override bool HitTest(Point point) => InputEnabled && base.HitTest(point);
    }

    private sealed class ControlRow : ViewCollection
    {
        private readonly Label label;
        private readonly View control;
        public ControlRow(string text, View control)
        {
            Add(label = Copy(text));
            label.Margin = 0;
            Add(this.control = control);
            control.HorizontalAlignment = HorizontalAlignment.Right;
            control.VerticalAlignment = VerticalAlignment.Middle;
        }
        protected override Size MeasureCore(Size available, IMeasureContext context)
        {
            var size = control.Measure(available, context);
            var text = label.Measure((NFloat.Max(0, available.Width - size.Width - 16), available.Height), context);
            return (available.Width, NFloat.Max(52, NFloat.Max(size.Height, text.Height) + 16));
        }
        protected override void ArrangeCore(Rect rect, IMeasureContext context)
        {
            var size = control.Measure(rect.Size, context);
            var labelSize = label.Measure((rect.Width - size.Width - 16, rect.Height), context);
            label.Arrange((rect.X, rect.Center.Y - labelSize.Height / 2, rect.Width - size.Width - 16, labelSize.Height), context);
            control.Arrange((rect.Right - size.Width, rect.Y + 8, size.Width, rect.Height - 16), context);
        }
    }
}
