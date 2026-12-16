// Body integration blocks adapted from Box2D v3.2.0 src/solver.c.
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-License-Identifier: MIT
using System.Numerics;

namespace Xui.Physics.Box2D;

public sealed partial class World
{
    private Action<int,int>? bodyJob;
    private float stageSeconds;
    private bool stagePositions, finalBodyStep;
    public int LastParallelBodyStageCount { get; private set; }

    private void IntegrateBodies(float dt, bool positions, bool last)
    {
        stageSeconds = dt;
        stagePositions = positions;
        finalBodyStep = last;
        var pool = Workers;
        if (pool == null || pool.Count == 1 || SolverBodies.Length < 128*pool.Count)
        {
            IntegrateBodyBlock(0,1);
            return;
        }
        // Reserve proxy updates before workers touch poses. Each body belongs to exactly one block.
        if (positions)
            foreach (var b in SolverBodies) if (b.InMotion) QueueBounds(b);
        pool.Run(bodyJob ??= IntegrateBodyBlock);
        LastParallelBodyStageCount++;
    }

    private void IntegrateBodyBlock(int worker, int count)
    {
        var set = SolverBodies;
        int from = (int)((long)set.Length*worker/count);
        int to = (int)((long)set.Length*(worker+1)/count);
        foreach (var b in set[from..to])
        {
            if (!stagePositions)
            {
                if (b.IsAwake) b.IntegrateLoads(Gravity,stageSeconds);
                continue;
            }
            b.WasAwake = b.IsAwake;
            if (!b.InMotion) continue;
            Vector2 delta = b.Velocity * stageSeconds;
            b.Position += b.MotionFraction * delta;
            b.Angle += b.MotionFraction * (b.AngularVelocity * stageSeconds);
            if (!b.IsKinematic) b.FinishLoads(Gravity,stageSeconds,finalBodyStep);
        }
    }
}
