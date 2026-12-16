using System.Globalization;
using System.Numerics;
using Xui.Physics.Box2D;
using Xunit;

namespace Xui.Core.Tests.Physics;

public class Box2DNativeParityTests
{
    public static IEnumerable<object[]> NativeCases()
    {
        using var stream = typeof(Box2DNativeParityTests).Assembly.GetManifestResourceStream("Box2D.CircleReference")!;
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line) yield return [line];
    }

    [Theory]
    [MemberData(nameof(NativeCases))]
    public void MatchesNativeRecord(string line)
    {
        var fields = line.Split(' ');
        float F(int i) => float.Parse(fields[i], CultureInfo.InvariantCulture);
        Vector2 V(int i) => new(F(i), F(i + 1));
        if (fields[0] == "ray")
        {
            var hit = new Circle(new(1, -2), 1.5f).CastRay(new(V(1), V(3), F(5)));
            Assert.Equal(F(6) == 1, hit.Hit);
            Near(V(7), hit.Normal);
            Near(V(9), hit.Point);
            Assert.InRange(MathF.Abs(hit.Fraction - F(11)), 0, 1e-6f);
            return;
        }

        var b = new Circle(new(.5f, 0), .5f);
        var transform = new Transform(V(1), F(3), F(4));
        var manifold = fields[0] switch
        {
            "circle" => Contacts.Collide(new Circle(default, 1), b, transform),
            "capsule" => Contacts.Collide(new Capsule(new(-1, 0), new(1, 0), .5f), b, transform),
            _ => throw new FormatException(line)
        };
        Assert.Equal((int)F(5), manifold.Count);
        Near(V(6), manifold.Normal);
        Near(V(8), manifold.First.Point);
        Assert.InRange(MathF.Abs(manifold.First.Separation - F(10)), 0, 1e-6f);
        Assert.Equal((ushort)F(11), manifold.First.Id);
    }

    [Fact]
    public void CircleIncludesBoundaryAndMeasuresInertiaAtItsOwnCenter()
    {
        var shape = new Circle(new(2, 3), 2);
        Assert.True(shape.Contains(new(4, 3)));
        Assert.False(shape.Contains(new(4.01f, 3)));
        var data = shape.ComputeMass(3);
        Assert.Equal(shape.Center, data.Center);
        Assert.Equal(12 * MathF.PI, data.Mass);
        Assert.Equal(2 * data.Mass, data.RotationalInertia);
    }

    private static void Near(Vector2 expected, Vector2 actual) =>
        Assert.InRange(Vector2.Distance(expected, actual), 0, 1e-6f);
}
