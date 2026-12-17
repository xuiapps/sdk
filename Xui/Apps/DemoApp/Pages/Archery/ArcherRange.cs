namespace Xui.Apps.DemoApp.Pages.Archery;

public sealed class ArcherRange : PhysicsGamePage
{
    public ArcherRange() : this(new RangeGame()) { }
    public ArcherRange(RangeGame game) : base(game, "Archer Range") { }
}
