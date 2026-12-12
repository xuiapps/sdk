namespace Xui.Apps.DemoApp.Docs.State.Gifts;

// xui-demo: state/gift-box
#region GiftScope
using Xui.Core.UI;
using Xui.ToolKit.UI.Controllers;
using Xui.Apps.DemoApp.Docs.State.Gifts;

public sealed partial class GiftScope : ViewController
{
    [Export] public GiftBox Box { get; } = new();
    protected override View Template() => new ScrollView { Content = new GiftPage { Margin = 16 } };
}
#endregion
