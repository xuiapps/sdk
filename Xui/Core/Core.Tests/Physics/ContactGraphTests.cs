using System.Numerics;
using Xui.Physics.Box2D;
using Xunit;

namespace Xui.Core.Tests.Physics;

public class ContactGraphTests
{
    [Fact]
    public void OverflowSupportsSurviveRemovalAndReentry()
    {
        var world = new World { Gravity = Vector2.Zero };
        var platform = world.AddBox(new(0, .5f), new(30, 1), 1);
        var supports = new Body[24];
        for (int i = 0; i < supports.Length; i++)
            supports[i] = world.AddCircle(new(i - 11.5f, -.25f), .25f, 0);

        Span<ContactImpulse> points = stackalloc ContactImpulse[2];
        for (int step = 0; step < 3; step++)
        {
            if (step == 1) supports[0].Position -= Vector2.UnitY;
            if (step == 2) supports[0].Position += Vector2.UnitY;
            world.Step(1f / 240);
            Assert.Equal(step == 1 ? 23 : 24, world.ContactCount);
            for (int i = 0; i < supports.Length; i++)
                Assert.Equal(step == 1 && i == 0 ? 0 : 1, world.GetContactImpulses(platform, supports[i], points));
        }
    }
}
