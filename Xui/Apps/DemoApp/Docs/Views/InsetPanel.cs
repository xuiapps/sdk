namespace Xui.Apps.DemoApp.Docs.Views;

#region InsetPanel
using System;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using NFloat = System.Runtime.InteropServices.NFloat;

public sealed class InsetPanel : View
{
    private View? content;
    private NFloat inset = 24;

    public View? Content
    {
        get => content;
        set => SetProtectedChild(ref content, value);
    }

    public NFloat Inset
    {
        get => inset;
        set => SetViewProperty(ref inset, NFloat.Max(0, value));
    }

    public override int Count => content is null ? 0 : 1;
    public override View this[int index] => index == 0 && content is not null
        ? content : throw new IndexOutOfRangeException();

    protected override Size MeasureCore(Size available, IMeasureContext context)
    {
        var inner = new Size(NFloat.Max(0, available.Width - Inset * 2),
            NFloat.Max(0, available.Height - Inset * 2));
        var desired = content?.Measure(inner, context) ?? Size.Empty;
        return new Size(desired.Width + Inset * 2, desired.Height + Inset * 2);
    }

    protected override void ArrangeCore(Rect rect, IMeasureContext context)
    {
        content?.Arrange(new Rect(rect.X + Inset, rect.Y + Inset,
            NFloat.Max(0, rect.Width - Inset * 2),
            NFloat.Max(0, rect.Height - Inset * 2)), context);
    }
}
#endregion
