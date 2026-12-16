using System.Globalization;
using Xui.Physics.Box2D;
using Xunit;

namespace Xui.Core.Tests.Physics;

public class RevoluteJointTests
{
    [Fact]
    public void MotorReversesAndHoldsBothStopsAgainstTheNativeTrace()
    {
        using var reader = new StreamReader(GetType().Assembly.GetManifestResourceStream("Box2D.RevoluteReference")!);
        foreach (bool limited in new[] { false, true })
        {
            var world = new World { Gravity = default };
            var post = world.AddBox(default, new(1), 0);
            post.Filter = new(1, 0);
            var wheel = world.AddBox(default, new(1), 1);
            var joint = world.AddRevolute(post, wheel, default, .8f, limited ? (-.45f,.45f) : null);
            joint.MotorSpeed = 3;
            float maxVelocityError = 0, maxTorqueError = 0;
            for (int i = 1; i <= 160; i++)
            {
                if (i == 81) joint.MotorSpeed = -3;
                world.Step(1f / 60);
                var f = Array.ConvertAll(reader.ReadLine()!.Split(' '), s => float.Parse(s, CultureInfo.InvariantCulture));
                float error = MathF.IEEERemainder(joint.Angle - f[1], MathF.Tau);
                Assert.True(MathF.Abs(error) < .005f, $"Angle at {i}: {joint.Angle}, native {f[1]}");
                maxVelocityError = MathF.Max(maxVelocityError, MathF.Abs(wheel.AngularVelocity - f[2]));
                maxTorqueError = MathF.Max(maxTorqueError, MathF.Abs(joint.MotorTorque - f[3]));
            }
            Assert.True(maxVelocityError < .03f && maxTorqueError < .01f, $"Velocity error {maxVelocityError}, torque error {maxTorqueError}");
        }
        Assert.Null(reader.ReadLine());
    }
}
