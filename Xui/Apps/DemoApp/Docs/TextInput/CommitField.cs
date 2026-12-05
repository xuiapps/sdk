namespace Xui.Apps.DemoApp.Docs.TextInput;

#region CommitField
using System;
using Xui.Core.Abstract.Events;
using Xui.Core.UI;

public sealed class CommitField : TextBox
{
    public Action<string>? Committed { get; set; }

    public override void OnKeyDown(ref KeyEventRef e)
    {
        if (e.Key == VirtualKey.Return && !e.IsRepeat && Editor.MarkedRange is null)
        {
            Committed?.Invoke(Text);
            e.Handled = true;
            return;
        }
        base.OnKeyDown(ref e);
    }
}
#endregion
