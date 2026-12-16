using System.Globalization;
using System.Numerics;
using Xui.Physics.Box2D;
using Xunit;

namespace Xui.Core.Tests.Physics;

public class RecycleTests
{
    [Fact]
    public void RestingAndRollingContactMatchesNativeRecycling()
    {
        var world = new World { Gravity = new(0,-5), ContactRecycleDistance = .05f };
        var floor = world.AddBox(new(0,-.5f),new(10,1),0);
        var ball = world.AddCircle(new(0,.5f),.5f,MathF.PI*.25f);
        using var r = new StreamReader(GetType().Assembly.GetManifestResourceStream("Box2D.RecycleReference")!);
        for (int tick=0;tick<120;tick++)
        {
            if (tick==40) ball.ApplyLinearImpulseToCenter(new(.15f,0));
            world.Step(1f/60);
            var f = Array.ConvertAll(r.ReadLine()!.Split(' '),s=>float.Parse(s,CultureInfo.InvariantCulture));
            Assert.Equal((int)f[1],world.LastRecycledPairs);
            Assert.InRange(Vector2.Distance(ball.Position,new(f[2],f[3])),0,.0001f);
            Assert.InRange(Vector2.Distance(ball.Velocity,new(f[4],f[5])),0,.0001f);
        }
        floor.EnableContactRecycling = false;
        world.Step(1f/60);
        Assert.Equal(0,world.LastRecycledPairs);
        Assert.Null(r.ReadLine());
    }

    [Fact]
    public void CapsuleSlidesAlongFloorAndStopsAtWall()
    {
        var world = new World();
        var floor = world.AddBox(new(0,-.5f),new(12,1),0);
        world.AddBox(new(3,2),new(.25f,4),0);
        var mover = new Capsule(new(0,.28f),new(0,.9f),.3f);
        Span<MoverHit> hits = stackalloc MoverHit[3];
        Assert.Equal(1,world.CollideMover(mover,hits));
        Assert.Equal(floor.Id,hits[0].Body);
        Span<CollisionPlane> planes = [hits[0].Plane];
        var solved = CharacterMover.Solve(new(4,-.5f),planes);
        Assert.InRange(solved.Delta.Y,.0149f,.0151f);
        float fraction=world.CastMover(mover,new(4,0));
        Assert.InRange(fraction,.63f,.66f);
        Assert.Equal(new Vector2(4,0),CharacterMover.ClipVelocity(new(4,-.5f),planes));
    }
}
