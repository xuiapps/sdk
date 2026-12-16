using System.Globalization;
using System.Numerics;
using Xunit;
using Xui.Physics.Box2D;

namespace Xui.Core.Tests.Physics;

public class DriveTests
{
    [Fact]
    public void MotorPogoMoverAndAngularSpringMatchPinnedNative()
    {
        using var r = new StreamReader(GetType().Assembly.GetManifestResourceStream("Box2D.DriveReference")!);
        for (int mode=0;mode<4;mode++)
        {
            var w = new World { Gravity = new(0,-5) };
            var post = w.AddCircle(default,.1f,0);
            post.Filter = new(1,0);
            var load = w.AddBox(new(0,1),new(1),1);
            switch (mode)
            {
                case 0:
                    var drive = w.AddMotor(post,load,post.Position,load.Position);
                    drive.SetVelocityDrive(new(1,.5f),2,8,1);
                    drive.SetSpringDrive(2,3,.7f,2,.3f);
                    break;
                case 1:
                    w.AddPogo(post,load,post.Position,load.Position,Vector2.UnitY,Vector2.UnitY,1.5f,2,.7f,4,18);
                    break;
                case 2:
                    w.AddMover(post,load,new(2,.7f),new(4,6));
                    break;
                case 3:
                    w.AddRevolute(post,load,load.Position).SetSpring(3,.6f,.45f);
                    break;
            }
            for (int tick=0;tick<90;tick++)
            {
                if(tick==40) load.ApplyLinearImpulseToCenter(new(.3f,-.5f));
                w.Step(1f/60);
                var f = Array.ConvertAll(r.ReadLine()!.Split(' '),s=>float.Parse(s,CultureInfo.InvariantCulture));
                Assert.InRange(Vector2.Distance(load.Position,new(f[2],f[3])),0,mode == 3 ? .0005f : .000003f);
                Assert.InRange(Vector2.Distance(load.Velocity,new(f[4],f[5])),0,.001f);
                Assert.InRange(MathF.Abs(load.AngularVelocity-f[6]),0,mode == 3 ? .002f : .000003f);
            }
        }
        Assert.Null(r.ReadLine());
    }
}
