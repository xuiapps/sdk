using System.Globalization;
using Xunit;
using Xui.Physics.Box2D;

namespace Xui.Core.Tests.Physics;

public class SubstepTests
{
    [Fact]
    public void LoadedContactAndFreeFlightMatchNativeAtFourSubstepCounts()
    {
        using var r = new StreamReader(GetType().Assembly.GetManifestResourceStream("Box2D.SubstepReference")!);
        for (int count=1; count<=8; count*=2)
        {
            var w = new World { Gravity = new(0,-5) };
            w.AddBox(new(0,-.5f),new(10,1),0);
            var b = w.AddBox(new(0,.5f),new(1),1);
            for (int tick=0; tick<45; tick++)
            {
                if (tick==5) b.ApplyForceToCenter(new(0,45));
                w.StepFrame(1f/60,count);
                var f = Array.ConvertAll(r.ReadLine()!.Split(' '), s=>float.Parse(s,CultureInfo.InvariantCulture));
                Assert.InRange(MathF.Abs(b.Position.Y-f[2]),0,.00015f);
                Assert.InRange(MathF.Abs(b.Velocity.Y-f[3]),0,.01f);
            }
        }
        Assert.Null(r.ReadLine());
    }
}
