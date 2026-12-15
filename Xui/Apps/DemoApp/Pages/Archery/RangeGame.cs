using System.Numerics;
using Xui.Physics.Box2D;

namespace Xui.Apps.DemoApp.Pages.Archery;

public sealed class RangeGame
{
    internal const float Tick = 1f / 240;
    internal static readonly Vector2 Bow = new(2, 2.4f);
    internal readonly World World = new();
    internal readonly Body[] Stands = new Body[3], Targets = new Body[3];
    internal readonly Body?[] Arrows = new Body?[6];
    internal readonly bool[] Hits = new bool[3];
    public int Shots { get; private set; }
    public int Score { get; private set; }
    private float elapsed;
    internal bool InMotion => Shots > 0 && elapsed < 4;
    public bool Finished => Score == 3 || (Shots == Arrows.Length && elapsed >= 4);

    public RangeGame()
    {
        World.AddBox(new(12, -.5f), new(30, 1), 0);
        for (int i = 0; i < 3; i++)
        {
            float x = 10 + 4.5f * i, height = 1.4f + 1.6f * i;
            Stands[i] = World.AddBox(new(x, height / 2), new(.54f, height), 0);
            Targets[i] = World.AddBox(new(x, height + .6f), new(1.2f), .38f);
        }
    }

    public void Shoot(Vector2 velocity)
    {
        if (Finished || Shots == Arrows.Length) return;
        var arrow = World.AddBox(Bow, new(.95f, .09f), .22f);
        arrow.Angle = MathF.Atan2(velocity.Y, velocity.X);
        arrow.Velocity = velocity;
        Arrows[Shots++] = arrow;
        elapsed = 0;
    }

    public void Step()
    {
        // Four substeps per 60 Hz frame keep arrows from crossing a target between tests.
        World.Step(Tick);
        elapsed += Tick;
        for (int i = 0; i < Shots; i++)
            for (int j = 0; j < Targets.Length; j++)
                if (!Hits[j] && World.Touching(Arrows[i]!, Targets[j]))
                {
                    Hits[j] = true;
                    Score++;
                }
    }
}
