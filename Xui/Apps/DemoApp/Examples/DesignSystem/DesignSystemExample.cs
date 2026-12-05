using System.Runtime.InteropServices;
using Xui.Apps.DemoApp.Examples;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Core.DI;
using Xui.ToolKit.UI.Design;

namespace Xui.Apps.DemoApp.Examples.DesignSystem;

/// <summary>
/// Root view for the Design System demo. Owns the design system state and
/// provides IDesignSystem and IDesignSystemEditor to all descendants via GetService.
/// </summary>
public class DesignSystemExample : Example, IDesignSystemEditor, IMobileExamplePresentation
{
    private NFloat primaryHue = 240;
    private NFloat whiteWeight = 0.02f, blackWeight = 0.12f;
    private ColorHarmony harmony = ColorHarmony.SplitComplementary;
    private ShapePreset shapePreset = ShapePreset.Soft;
    private NeutralStyle neutralStyle = NeutralStyle.Monochrome;
    private SizingPreset sizingPreset = SizingPreset.Mobile;
    private MotionPreset motionPreset = MotionPreset.Normal;
    private XuiDesignSystem? designSystem;
    private readonly DesignSystemResponsiveContent responsiveContent;

    public DesignSystemExample() : this(false) { }

    internal DesignSystemExample(bool useDesktopSizing)
    {
        Title = "Design System";
        if (useDesktopSizing) sizingPreset = SizingPreset.Desktop;
        Content = responsiveContent = new DesignSystemResponsiveContent(new DesktopDesignSystemView());
    }

    /// <inheritdoc/>
    public void UseMobilePresentation() => responsiveContent.UseMobilePresentation();

    NFloat IDesignSystemEditor.PrimaryHue => primaryHue;
    NFloat IDesignSystemEditor.WhiteWeight => whiteWeight;
    NFloat IDesignSystemEditor.BlackWeight => blackWeight;

    void IDesignSystemEditor.SetShade(NFloat white, NFloat black)
    {
        white = NFloat.Clamp(white, 0, 1);
        black = NFloat.Clamp(black, 0, 1 - white);
        if (whiteWeight == white && blackWeight == black) return;
        whiteWeight = white;
        blackWeight = black;
        RebuildDesignSystem();
    }
    ColorHarmony IDesignSystemEditor.Harmony => harmony;
    ShapePreset IDesignSystemEditor.ShapePreset => shapePreset;
    SizingPreset IDesignSystemEditor.SizingPreset => sizingPreset;
    NeutralStyle IDesignSystemEditor.NeutralStyle => neutralStyle;
    MotionPreset IDesignSystemEditor.MotionPreset => motionPreset;

    public override object? GetService(Type serviceType)
    {
        if (serviceType == typeof(IDesignSystem) && designSystem != null)
            return designSystem;
        if (serviceType == typeof(IDesignSystemEditor))
            return this;
        return base.GetService(serviceType);
    }

    protected override void OnActivate()
    {
        base.OnActivate();
        RebuildDesignSystem();
    }

    void IDesignSystemEditor.SetHue(NFloat hue)
    {
        if (primaryHue == hue) return;
        primaryHue = hue;
        RebuildDesignSystem();
    }

    void IDesignSystemEditor.SetHarmony(ColorHarmony h)
    {
        harmony = h;
        RebuildDesignSystem();
    }

    void IDesignSystemEditor.SetShapePreset(ShapePreset preset)
    {
        shapePreset = preset;
        RebuildDesignSystem();
    }

    void IDesignSystemEditor.SetSizingPreset(SizingPreset preset)
    {
        sizingPreset = preset;
        RebuildDesignSystem();
    }

    void IDesignSystemEditor.SetNeutralStyle(NeutralStyle style)
    {
        neutralStyle = style;
        RebuildDesignSystem();
    }

    void IDesignSystemEditor.SetMotionPreset(MotionPreset preset)
    {
        motionPreset = preset;
        RebuildDesignSystem();
    }

    private void RebuildDesignSystem()
    {
        var device = this.GetService(typeof(IDeviceInfo)) as IDeviceInfo;
        if (device == null) return;

        var hueColor = ColorWheelView.HueColor(primaryHue);
        var hueWeight = 1 - whiteWeight - blackWeight;
        var shade = new Oklch(new Color(
            hueColor.Red * hueWeight + whiteWeight,
            hueColor.Green * hueWeight + whiteWeight,
            hueColor.Blue * hueWeight + whiteWeight, 1));
        var options = new XuiDesignSystemOptions
        {
            PrimaryHue = shade.C > 0.0001f ? shade.H : primaryHue,
            PrimaryLightness = shade.L,
            Harmony = harmony,
            Chroma = shade.C < 0.0001f ? 0 : shade.C,
            Shape = shapePreset,
            Sizing = sizingPreset,
            NeutralStyle = neutralStyle,
            Motion = motionPreset,
        };

        if (designSystem is null)
            designSystem = new XuiDesignSystem(options, device);
        else
            designSystem.Update(options, device);

        this.InvalidateRender();
    }
}
