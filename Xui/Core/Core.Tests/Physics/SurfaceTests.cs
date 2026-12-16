using System.Globalization;
using System.Numerics;
using Xui.Physics.Box2D;
using Xunit;

namespace Xui.Core.Tests.Physics;

public class SurfaceTests
{
    [Fact]
    public void LargePrevalidatedPolygonCanBecomeDynamic()
    {
        var world = new World();
        var vertices = Enumerable.Range(0,16).Select(i =>
            new Vector2(MathF.Cos(i*MathF.Tau/16),MathF.Sin(i*MathF.Tau/16))).ToArray();
        var body = world.AddPolygon(default,vertices,0);
        world.SetBodyType(body,BodyType.Dynamic);
        Assert.InRange(body.Mass,3.06f,3.07f);
        Assert.InRange(body.RotationalInertia,1.48f,1.51f);
    }

    [Fact]
    public void MaterialMixerCanMakeOnlyTheTaggedSurfaceSlippery()
    {
        var world = new World { Gravity = new(0,-5) };
        var floor = world.AddBox(new(0,-.5f),new(10,1),0);
        var box = world.AddBox(new(0,.5f),new(1),1);
        world.SetShapeMaterial(floor.PrimaryShape,new(.5f,0,0,2,42));
        world.MixFriction = static (a,idA,b,idB) => idA == 42 || idB == 42 ? 0 : MathF.Sqrt(a*b);
        var copy = world.Fork(out var objects);
        for (int i=0;i<60;i++) copy.Step(1f/60);
        Assert.Equal(0, objects.Resolve(box).Velocity.X);
        world.MixFriction = null;
        for (int i=0;i<60;i++) world.Step(1f/60);
        Assert.True(box.Velocity.X > 1);
    }

    [Fact]
    public void ClosedChainMovesAsOneBodyAndRetiresEveryEdge()
    {
        var world = new World();
        var chain = world.AddChain(new(2,0),[new(-1,-1),new(1,-1),new(1,1),new(-1,1)],true);
        Span<ShapeId> edges = stackalloc ShapeId[4];
        Assert.Equal(4,world.GetShapes(chain,edges));
        var hit = world.CastRay(new(new(2,4),new(0,-6)),out var body,out var shape);
        Assert.True(hit.Hit);
        Assert.Equal(chain.Id,body);
        Assert.Equal(edges[2],shape);
        chain.Position = new(7,0);
        chain.Angle = MathF.PI/2;
        hit = world.CastRay(new(new(7,4),new(0,-6)),out body,out shape);
        Assert.True(hit.Hit);
        Assert.Equal(edges[1],shape);
        Assert.True(world.RemoveBody(chain));
        foreach (var edge in edges) Assert.False(world.TryGetShapeBody(edge,out _));
    }

    [Fact]
    public void SpringForceCapsAndRestLengthFollowNative()
    {
        var world = new World { Gravity = new(0,-5) };
        var post = world.AddCompound(new(0,4),BodyType.Static);
        var load = world.AddBox(new(0,2),new(1),1);
        var joint = world.AddDistance(post,load,post.Position,load.Position,1,4,.8f);
        joint.SetSpringForceRange(-2,0);
        using var r = new StreamReader(GetType().Assembly.GetManifestResourceStream("Box2D.SpringCapReference")!);
        for (int tick = 0; tick < 300; tick++)
        {
            if (tick == 100) joint.SetSpringForceRange(-20,4);
            if (tick == 220) joint.RestLength = 2;
            world.Step(1f/60);
            var f = Array.ConvertAll(r.ReadLine()!.Split(' '), s => float.Parse(s,CultureInfo.InvariantCulture));
            Assert.InRange(MathF.Abs(joint.Length-f[1]),0,.0001f);
            Assert.InRange(MathF.Abs(load.Velocity.Y-f[2]),0,.001f);
            Assert.InRange(MathF.Abs(joint.SpringForce-f[3]),0,.003f);
        }
    }

    [Fact]
    public void RadialImpulseMatchesNativeAtEdgesAndInside()
    {
        var world = new World();
        var body = world.AddBox(new(1,2),new(2,1),2);
        using var r = new StreamReader(GetType().Assembly.GetManifestResourceStream("Box2D.RadialReference")!);
        for (int i = 0; i < 49; i++)
        {
            body.Velocity = default;
            body.AngularVelocity = 0;
            world.Explode(new(i%7-2, i/7-1),1,2,i%2 == 0 ? 3 : -3);
            var f = Array.ConvertAll(r.ReadLine()!.Split(' '), s => float.Parse(s,CultureInfo.InvariantCulture));
            Assert.InRange(Vector2.Distance(body.Velocity,new(f[1],f[2])),0,1e-5f);
            Assert.InRange(MathF.Abs(body.AngularVelocity-f[3]),0,1e-5f);
        }
    }

    [Fact]
    public void PartialTreeRebuildRetainsCleanBranches()
    {
        var tree = new DynamicTree();
        int id = 0;
        for (int i=0;i<64;i++) id = tree.CreateProxy(new(new(i,0),new(i+1,1)));
        Assert.Equal(64,tree.Rebuild());
        Assert.Equal(1,tree.Rebuild(false));
        tree.MoveProxy(id,new(new(-10,0),new(-9,1)));
        Assert.InRange(tree.Rebuild(false),2,63);
        Span<int> hit = stackalloc int[1];
        Assert.Equal(1,tree.Query(new(new(-10,0),new(-9,1)),hit));
        Assert.Equal(id,hit[0]);
        Assert.Equal(64,tree.Query(new(new(-20,-2),new(70,2)),hit));
    }

    [Fact]
    public void DensityFromZeroShiftsCenterWithoutMovingFixtures()
    {
        var world = new World();
        var body = world.AddCompound(new(4,3));
        var s = world.AttachShape(body,new([new Vector2(2,0)],1),0);
        Assert.True(world.SetFixtureDensity(s,2));
        Assert.Equal(new Vector2(6,3),body.Position);
        Assert.Equal(new Vector2(4,3),body.Origin);
        Assert.InRange(MathF.Abs(body.Mass-2*MathF.PI),0,1e-6f);
    }

    [Fact]
    public void ConveyorAndRollingResistanceMatchNative()
    {
        var world = new World { Gravity = new(0,-5) };
        var floor = world.AddBox(new(0,-.5f),new(10,1),0);
        var ball = world.AddCircle(new(0,.5f),.5f,MathF.PI*.25f);
        Assert.True(world.SetShapeMaterial(floor.PrimaryShape,new(.5f,0,.12f,2)));
        using var r = new StreamReader(GetType().Assembly.GetManifestResourceStream("Box2D.ConveyorReference")!);
        for (int tick = 0; tick < 120; tick++)
        {
            if (tick == 40) ball.ApplyLinearImpulseToCenter(new(.15f,0));
            world.Step(1f/60);
            var f = Array.ConvertAll(r.ReadLine()!.Split(' '), s => float.Parse(s,CultureInfo.InvariantCulture));
            Assert.InRange(Vector2.Distance(ball.Position,new(f[2],f[3])),0,.0001f);
            Assert.InRange(Vector2.Distance(ball.Velocity,new(f[4],f[5])),0,.0001f);
            Assert.InRange(MathF.Abs(ball.AngularVelocity-f[6]),0,.0001f);
        }
        Assert.True(world.RemoveBody(ball));
        Assert.False(world.TryGetShapeBody(ball.PrimaryShape,out _));
    }

    [Fact]
    public void OnlyTheIslandLosingContactSplits()
    {
        var world = new World { EnableSleep = true, Gravity = default };
        var a = world.AddCircle(default,.5f,1);
        var b = world.AddCircle(new(1,0),.5f,1);
        var c = world.AddCircle(new(7,0),.5f,1);
        world.AddCircle(new(8,0),.5f,1);
        for (int i = 0; i < 80; i++) world.Step(1f/60);
        a.AllowSleep = false;
        b.Position = new(3,0);
        world.Step(1f/60);
        Assert.Equal(2,world.LastSplitBodyCount);
        Assert.Equal(1,world.IslandRebuildCount);
        for (int i = 0; i < 80; i++) world.Step(1f/60);
        Assert.True(a.IsAwake);
        Assert.False(b.IsAwake || c.IsAwake);
    }

    [Fact]
    public void SweptBoxPrunesDiagonalMissesAndCountsBeyondTheBuffer()
    {
        var tree = new DynamicTree();
        for (int i=0;i<20;i++)
        {
            tree.CreateProxy(new(new(i,i),new(i+.25f,i+.25f)),1);
            tree.CreateProxy(new(new(i,i+4),new(i+.5f,i+4.5f)),1);
            tree.CreateProxy(new(new(i,i),new(i+.25f,i+.25f)),2);
        }
        Span<int> one = stackalloc int[1];
        Assert.Equal(20, tree.QuerySweep(new(new(-1.5f),new(-.5f)),new(21),1,one,1));
        Assert.Equal(11, tree.QuerySweep(new(new(-1.5f),new(-.5f)),new(21),.5f,one,1));
    }
}
