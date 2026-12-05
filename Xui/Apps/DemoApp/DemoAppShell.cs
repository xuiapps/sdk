using Xui.Core.Canvas;
using Xui.Apps.DemoApp.Desktop;
using Xui.Core.Math2D;
using Xui.Core.UI;
using NFloat = System.Runtime.InteropServices.NFloat;

namespace Xui.Apps.DemoApp;

/// <summary>Hosts DemoApp content and its window-level diagnostics footer.</summary>
public sealed class DemoAppShell : View
{
    public static readonly NFloat FooterHeight = 18;

    private readonly View content;
    private readonly DesktopDemoShell? desktop;
    private readonly DemoAppFooter? footer;

    public DemoAppShell(View content, LayoutFrameInstruments instruments, bool isFooterVisible)
    {
        this.content = content;
        this.desktop = content as DesktopDemoShell;
        if (desktop is not null) desktop.ContentBottomInset = isFooterVisible ? FooterHeight : 0;
        this.AddProtectedChild(content);
        if (isFooterVisible)
        {
            this.footer = new DemoAppFooter(instruments, desktop);
            this.AddProtectedChild(this.footer);
        }
    }

    public override int Count => footer is null ? 1 : 2;
    public override View this[int index] => index switch
    {
        0 => content,
        1 when footer is not null => footer,
        _ => throw new IndexOutOfRangeException(),
    };

    protected override Size MeasureCore(Size available, IMeasureContext context)
    {
        var footerHeight = footer is null ? 0 : FooterHeight;
        var reservedHeight = desktop is null ? footerHeight : 0;
        var contentSize = content.Measure(new Size(available.Width, NFloat.Max(0, available.Height - reservedHeight)), context);
        var footerSize = footer?.Measure(new Size(available.Width, footerHeight), context) ?? Size.Empty;
        return new Size(NFloat.Max(contentSize.Width, footerSize.Width), contentSize.Height + reservedHeight);
    }

    protected override void ArrangeCore(Rect rect, IMeasureContext context)
    {
        var footerHeight = footer is null ? 0 : FooterHeight;
        var contentHeight = NFloat.Max(0, rect.Height - (desktop is null ? footerHeight : 0));
        content.Arrange(new Rect(rect.X, rect.Y, rect.Width, contentHeight), context);
        // The desktop sidebar spans both the demo and footer rows.
        var footerLeft = desktop?.DemoAreaLeft ?? rect.X;
        footer?.Arrange(new Rect(footerLeft, rect.Bottom - footerHeight, NFloat.Max(0, rect.Right - footerLeft), footerHeight), context);
    }

    protected override void RenderCore(IContext context)
    {
        this.RenderChild(context, content);
        if (footer is not null)
            this.RenderChild(context, footer);
    }
}

/// <summary>Draws DemoApp's window-level layout counters at the bottom-right edge.</summary>
internal sealed class DemoAppFooter : View
{
    private readonly LayoutFrameInstruments instruments;
    private readonly DesktopDemoShell? desktop;

    public DemoAppFooter(LayoutFrameInstruments instruments, DesktopDemoShell? desktop)
    {
        this.instruments = instruments;
        this.desktop = desktop;
    }

    protected override Size MeasureCore(Size available, IMeasureContext context) => available;

    protected override void RenderCore(IContext context)
    {
        context.SetFont(new Font(10, "Inter"));
        context.TextBaseline = TextBaseline.Middle;
        context.SetFill(DesktopStyle.Muted);
        var measurementsLeft = Frame.Left;
        if (desktop is not null)
        {
            var platformLabel = (GetService(typeof(Xui.Core.DI.IDeviceInfo)) as Xui.Core.DI.IDeviceInfo)?.Platform == Xui.Core.DI.DevicePlatform.Browser
                ? ".NET 10  /  WebAssembly" : ".NET 10  /  Native desktop";
            context.TextAlign = TextAlign.Left;
            context.FillText(platformLabel, new Point(desktop.DemoAreaLeft, Frame.Center.Y - 2));
            measurementsLeft = desktop.DemoAreaLeft + context.MeasureText(platformLabel).Size.Width + 24;
        }
        context.TextAlign = TextAlign.Right;
        context.Save();
        context.BeginPath();
        context.Rect(new Rect(measurementsLeft, Frame.Y, NFloat.Max(0, Frame.Right - measurementsLeft), Frame.Height));
        context.Clip();
        var right = Frame.Right - DesktopStyle.WindowRightInset;
        DrawMetric(context, ref right, "CPU:", FormattableString.Invariant($"{instruments.ElapsedMilliseconds:F2}"), 110, "ms");
        DrawMetric(context, ref right, "TextMeasure:", FormattableString.Invariant($"{instruments.TextMeasureMilliseconds:F2}"), 150, "ms");
        DrawMetric(context, ref right, "Views:", instruments.UniqueViewCount.ToString(), 90);
        DrawMetric(context, ref right, "Render:", instruments.RenderCount.ToString(), 90);
        DrawMetric(context, ref right, "Arrange:", instruments.ArrangeCount.ToString(), 90);
        DrawMetric(context, ref right, "Measure:", instruments.MeasureCount.ToString(), 90);
        DrawMetric(context, ref right, "Anim:", instruments.AnimationCount.ToString(), 90);
        context.Restore();
    }

    private void DrawMetric(IContext context, ref NFloat right, string label, string value, NFloat width, string? unit = null)
    {
        // Anchor labels, values and units independently so digit-count changes never
        // move another measurement. Compact value slots leave more space between pairs.
        NFloat valueWidth = unit is null ? 24 : 32;
        NFloat unitWidth = unit is null ? 0 : 16;
        var valueRight = right - unitWidth;
        var baseline = Frame.Center.Y - 2;
        context.FillText(label, new Point(valueRight - valueWidth - 3, baseline));
        context.Save();
        context.BeginPath();
        context.Rect(new Rect(valueRight - valueWidth, Frame.Y, valueWidth, Frame.Height));
        context.Clip();
        context.FillText(value, new Point(valueRight, baseline));
        context.Restore();
        if (unit is not null)
            context.FillText(unit, new Point(right, baseline));
        right -= width;
    }
}
