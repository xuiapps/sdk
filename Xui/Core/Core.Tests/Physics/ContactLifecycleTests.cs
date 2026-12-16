using System.Globalization;
using System.Numerics;
using Xui.Physics.Box2D;
using Xunit;

namespace Xui.Core.Tests.Physics;

public class ContactLifecycleTests
{
    [Fact]
    public void StationaryRefilteringMatchesNativeBeginAndEndEvents()
    {
        var world = new World { Gravity = Vector2.Zero };
        var floor = world.AddCircle(default, 1, 0);
        floor.Filter = new(1, 2, 7);
        var visitor = world.AddCircle(new(2, 0), 1, 1);
        using var stream = GetType().Assembly.GetManifestResourceStream("Box2D.FilterReference")!;
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
        {
            var fields = line.Split(' ');
            visitor.Filter = new(ulong.Parse(fields[0], CultureInfo.InvariantCulture),
                ulong.Parse(fields[1], CultureInfo.InvariantCulture), int.Parse(fields[2], CultureInfo.InvariantCulture));
            int begin = 0, end = 0;
            for (int i = 0; i < 4; i++)
            {
                world.Step(1f / 240);
                foreach (var pair in world.BeginContacts) { Assert.Equal(new(floor, visitor), pair); begin++; }
                foreach (var pair in world.EndContacts) { Assert.Equal(new(floor, visitor), pair); end++; }
            }
            Assert.Equal(int.Parse(fields[3], CultureInfo.InvariantCulture), begin);
            Assert.Equal(int.Parse(fields[4], CultureInfo.InvariantCulture), end);
        }
        floor.Filter = visitor.Filter = new(1, ulong.MaxValue, -1);
        world.Step(1f / 240);
        Assert.Single(world.EndContacts.ToArray());
        Assert.False(world.Touching(floor, visitor));
    }

    [Fact]
    public void PairsInsideMarginsNeedNoNewTreeSearch()
    {
        var phase = new BroadPhase();
        phase.Add(new(Vector2.Zero, Vector2.One), false);
        phase.Add(new(new(1.04f, 0), new(2.04f, 1)), true);
        Assert.Empty(phase.FindPairs().ToArray());
        Assert.Equal(2, phase.LastQueryCount);
        phase.Update(1, new(new(1.01f, 0), new(2.01f, 1)));
        Assert.Single(phase.FindPairs().ToArray());
        Assert.Equal(0, phase.LastQueryCount);
        phase.Update(0, new(new(10, 0), new(11, 1)));
        Assert.Empty(phase.FindPairs().ToArray());
        Assert.Equal(1, phase.LastQueryCount);
        phase.Update(0, new(Vector2.Zero, Vector2.One));
        Assert.Single(phase.FindPairs().ToArray());
        Assert.Equal(1, phase.LastQueryCount);
    }
}
