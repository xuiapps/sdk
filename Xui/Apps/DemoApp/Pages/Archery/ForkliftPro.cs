namespace Xui.Apps.DemoApp.Pages.Archery;

public sealed class ForkliftPro : PhysicsGamePage
{
    public ForkliftPro() : this(new RangeGame(RangeLevel.LoadingRamp)) { }
    public ForkliftPro(RangeGame game) : base(game, "Forklift Pro") { }
}
