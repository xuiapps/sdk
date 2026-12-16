using System.Globalization;
using System.Numerics;
using Xui.Physics.Box2D;
using Xunit;

namespace Xui.Core.Tests.Physics;

public class MoverTests
{
    [Fact]
    public void ClippedVelocitiesAndLimitedPlanePushMatchNative()
    {
        Span<CollisionPlane> p = [new(Vector2.UnitY,.2f,10), new(new(.8f,.6f),.55f,.45f), new(-Vector2.UnitX,-.8f,2,false)];
        using var r = new StreamReader(GetType().Assembly.GetManifestResourceStream("Box2D.MoverReference")!);
        for (int i = 0; i < 81; i++)
        {
            var f = Array.ConvertAll(r.ReadLine()!.Split(' '), s => float.Parse(s,CultureInfo.InvariantCulture));
            var v = new Vector2(f[0]*.32f,f[1]*.24f);
            var result = CharacterMover.Solve(v,p);
            Assert.Equal((int)f[4],result.Iterations);
            Assert.InRange(Vector2.Distance(result.Delta,new(f[2],f[3])),0,.000002f);
            for (int j = 0; j < 3; j++) Assert.InRange(MathF.Abs(p[j].Push-f[5+j]),0,.000002f);
            Assert.InRange(Vector2.Distance(CharacterMover.ClipVelocity(v,p),new(f[8],f[9])),0,.000002f);
        }
        Assert.Null(r.ReadLine());
    }
}
