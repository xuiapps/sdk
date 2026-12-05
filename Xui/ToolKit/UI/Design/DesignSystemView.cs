using Xui.Core.Canvas;
using Xui.Core.DI;
using Xui.Core.Math2D;
using Xui.Core.UI;

namespace Xui.ToolKit.UI.Design;

/// <summary>Provides a device-aware design system to a subtree of controls.</summary>
public sealed class DesignSystemView : View
{
    private readonly View content;
    private readonly XuiDesignSystemOptions? options;
    private XuiDesignSystem? design;
    private IDeviceInfo? device;

    /// <summary>Wraps content with the supplied theme, or the default Xui theme.</summary>
    public DesignSystemView(View content, XuiDesignSystemOptions? options = null)
    {
        this.content = content;
        this.options = options;
        AddProtectedChild(content);
    }

    /// <inheritdoc/>
    public override int Count => 1;
    /// <inheritdoc/>
    public override View this[int index] => index == 0 ? content : throw new IndexOutOfRangeException();
    /// <inheritdoc/>
    public override object? GetService(Type type) => type == typeof(IDesignSystem) && design is not null ? design : base.GetService(type);

    /// <inheritdoc/>
    protected override void OnActivate()
    {
        base.OnActivate();
        device = GetService(typeof(IDeviceInfo)) as IDeviceInfo;
        if (device is null) return;
        design = new XuiDesignSystem(Options(), device);
        device.Changed += UpdateTheme;
    }

    private XuiDesignSystemOptions Options() => options ?? new()
    {
        PrimaryHue = 304, SecondaryHue = 272, Chroma = 0.22f,
        Sizing = device?.FormFactor == DeviceFormFactor.Desktop ? SizingPreset.Desktop : SizingPreset.Mobile,
        DefaultFontFamily = "Inter",
    };

    private void UpdateTheme()
    {
        if (device is not null) design?.Update(Options(), device);
        Invalidate();
    }

    /// <inheritdoc/>
    protected override void OnDeactivate()
    {
        if (device is not null) device.Changed -= UpdateTheme;
        device = null;
        base.OnDeactivate();
    }

    /// <inheritdoc/>
    protected override Size MeasureCore(Size available, IMeasureContext context) => content.Measure(available, context);
    /// <inheritdoc/>
    protected override void ArrangeCore(Rect rect, IMeasureContext context) => content.Arrange(rect, context);
}
