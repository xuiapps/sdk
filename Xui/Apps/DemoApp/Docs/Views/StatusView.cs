namespace Xui.Apps.DemoApp.Docs.Views;

#region StatusView
using System;
using Xui.Core.Canvas;
using Xui.Core.UI;

// Publish on the UI thread; a background producer must dispatch first.
public sealed class StatusSource
{
    public string Text { get; private set; } = "Waiting for a message";
    public event Action? Changed;

    public void Publish(string text)
    {
        Text = text;
        Changed?.Invoke();
    }
}

public sealed class StatusView(StatusSource source) : View
{
    protected override void OnActivate()
    {
        source.Changed += OnChanged;
        InvalidateRender();
    }

    protected override void OnDeactivate() => source.Changed -= OnChanged;

    private void OnChanged() => InvalidateRender();

    protected override void RenderCore(IContext context)
    {
        context.SetFill(new Color(0x8538CEFF));
        context.SetFont(new Font(18, "Inter"));
        context.TextBaseline = TextBaseline.Middle;
        context.FillText(source.Text, (Frame.X + 16, Frame.Center.Y));
    }
}
#endregion
