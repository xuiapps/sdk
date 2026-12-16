using System.Globalization;
using System.Numerics;
using Xui.Physics.Box2D;
using Xunit;

namespace Xui.Core.Tests.Physics;

public class BoxContactTests
{
    [Fact]
    public void SpeculativeCornersAndFacesMatchNativeFeatureIds()
    {
        using var stream = typeof(BoxContactTests).Assembly.GetManifestResourceStream("Box2D.BoxReference")!;
        using var reader = new StreamReader(stream);
        Span<ContactImpulse> points = stackalloc ContactImpulse[2];
        while (reader.ReadLine() is { } line)
        {
            var fields = line.Split(' ');
            Vector2 offset = new(float.Parse(fields[0], CultureInfo.InvariantCulture),
                float.Parse(fields[1], CultureInfo.InvariantCulture));
            var world = new World { Gravity = Vector2.Zero };
            var fixedBox = world.AddBox(default, Vector2.One, 0);
            var movingBox = world.AddBox(offset, Vector2.One, 1);
            world.Step(1f / 240);
            int count = world.GetContactImpulses(fixedBox, movingBox, points);
            Assert.Equal(int.Parse(fields[2], CultureInfo.InvariantCulture), count);
            for (int i = 0; i < count; i++)
            {
                Assert.Equal(int.Parse(fields[3 + i], CultureInfo.InvariantCulture), points[i].FeatureId);
                Assert.Equal(0f, points[i].NormalImpulse);
            }
            Assert.False(world.Touching(fixedBox, movingBox));
        }
    }
}
