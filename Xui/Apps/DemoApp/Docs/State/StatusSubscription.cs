namespace Xui.Apps.DemoApp.Docs.State;

#region StatusSubscription
using System;
using Xui.Core.UI;

// This model and its subscribers are used only on the UI thread.
public sealed class StatusModel
{
    public string Message { get; private set; } = "Ready";
    public event Action? Changed;

    public void SetMessage(string value)
    {
        if (Message == value) return;
        Message = value;
        Changed?.Invoke();
    }
}

public sealed class StatusSubscription : Label
{
    private readonly StatusModel model;
    public StatusSubscription(StatusModel model) { this.model = model; Text = model.Message; }

    protected override void OnActivate()
    {
        base.OnActivate();
        model.Changed += UpdateText;
        UpdateText();
    }

    protected override void OnDeactivate()
    {
        model.Changed -= UpdateText;
        base.OnDeactivate();
    }

    private void UpdateText() => Text = model.Message;
}
#endregion
