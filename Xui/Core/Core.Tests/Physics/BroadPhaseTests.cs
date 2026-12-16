using System.Numerics;
using Xui.Physics.Box2D;
using Xunit;

namespace Xui.Core.Tests.Physics;

public class BroadPhaseTests
{
    [Fact]
    public void MovingCandidatesMatchSweepAndBruteForce()
    {
        var phase = new BroadPhase();
        var boxes = new Aabb[96];
        var dynamic = new bool[boxes.Length];
        var random = new Random(4307);
        for (int i = 0; i < boxes.Length; i++)
        {
            Vector2 lower = new(random.Next(-10, 10), random.Next(-8, 8));
            boxes[i] = new(lower, lower + new Vector2(random.Next(1, 4), random.Next(1, 4)));
            dynamic[i] = i % 3 != 0;
            phase.Add(boxes[i], dynamic[i]);
        }

        for (int frame = 0; frame < 80; frame++)
        {
            for (int i = frame % 4; i < boxes.Length; i += 4)
            {
                // Both sub-margin motion and teleports, including edits to static bodies.
                float scale = frame % 5 == 0 ? 8 : .015f;
                Vector2 delta = new((random.NextSingle() - .5f) * scale, (random.NextSingle() - .5f) * scale);
                boxes[i] = new(boxes[i].Lower + delta, boxes[i].Upper + delta);
                phase.Update(i, boxes[i]);
            }
            var expected = new List<(int, int)>();
            var swept = new List<(int, int)>();
            var order = Enumerable.Range(0, boxes.Length).OrderBy(i => boxes[i].Lower.X).ToArray();
            for (int i = 0; i < boxes.Length; i++)
            {
                for (int j = i + 1; j < boxes.Length; j++)
                {
                    if ((dynamic[i] || dynamic[j]) && Near(boxes[i], boxes[j])) expected.Add((i, j));
                }
                int a = order[i];
                for (int j = i + 1; j < boxes.Length; j++)
                {
                    int b = order[j];
                    if (boxes[b].Lower.X > boxes[a].Upper.X + World.SpeculativeDistance) break;
                    if ((dynamic[a] || dynamic[b]) && Near(boxes[a], boxes[b]))
                        swept.Add((Math.Min(a, b), Math.Max(a, b)));
                }
            }
            swept.Sort();
            Assert.Equal(expected, swept);
            Assert.Equal(expected, phase.FindPairs().ToArray());
        }
    }

    private static bool Near(Aabb a, Aabb b) =>
        a.Lower.X <= b.Upper.X + World.SpeculativeDistance && b.Lower.X <= a.Upper.X + World.SpeculativeDistance &&
        a.Lower.Y <= b.Upper.Y + World.SpeculativeDistance && b.Lower.Y <= a.Upper.Y + World.SpeculativeDistance;

    [Fact]
    public void SpeculativeBoundaryIsInclusiveAndFatMarginIsExcluded()
    {
        var phase = new BroadPhase();
        phase.Add(new(Vector2.Zero, Vector2.One), false);
        float edge = 1 + World.SpeculativeDistance;
        var lower = new Vector2(edge);
        phase.Add(new(lower, lower + Vector2.One), true);
        Assert.Equal(new[] { (0, 1) }, phase.FindPairs().ToArray());
        lower.X = MathF.BitIncrement(edge);
        phase.Update(1, new(lower, lower + Vector2.One));
        Assert.Empty(phase.FindPairs().ToArray());
    }
}
