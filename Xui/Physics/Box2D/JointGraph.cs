// Adapted from Box2D v3.2.0 src/constraint_graph.c and src/solver.c.
// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
namespace Xui.Physics.Box2D;

/// <summary>A registered pair constraint in the world solver.</summary>
public abstract class Joint
{
    private protected Joint() { }
    internal abstract Body A { get; }
    internal abstract Body B { get; }
    public abstract System.Numerics.Vector2 AnchorA { get; }
    public abstract System.Numerics.Vector2 AnchorB { get; }
    internal virtual bool SuppressesCollision => true;
    internal bool IsActive => A.IsAwake || B.IsAwake;
    internal abstract Joint CloneFor(Body first, Body second);
    internal abstract void ShiftCenter(Body body, System.Numerics.Vector2 shift);
    internal abstract void Prepare(float seconds, bool warmStart);
    internal abstract void Solve(bool relax);
    internal int Color = -1;
    internal bool ResetImpulse;
    internal void PrepareStep(float seconds, bool warm)
    {
        Prepare(seconds, warm && !ResetImpulse);
        ResetImpulse = false;
    }
}

public sealed partial class World
{
    private readonly List<Joint> graphJoints = [];
    private readonly List<Joint>?[] jointColors = new List<Joint>?[ColorCount];

    private List<Joint>? scheduledJoints;
    private Action<int, int>? jointWorker;
    private bool jointRelax;
    public int LastParallelJointStageCount { get; private set; }

    private void SolveJointColor(List<Joint> joints, int color, bool relax)
    {
        if (color == Overflow || Workers is not { Count: > 1 } pool || joints.Count < 64 * pool.Count)
        {
            foreach (var joint in joints) joint.Solve(relax);
            return;
        }

        scheduledJoints = joints;
        jointRelax = relax;
        pool.Run(jointWorker ??= SolveJointBlock);
        LastParallelJointStageCount++;
        scheduledJoints = null;
    }

    private void SolveJointBlock(int worker, int count)
    {
        var joints = scheduledJoints!;
        int start = (int)((long)joints.Count * worker / count);
        int end = (int)((long)joints.Count * (worker + 1) / count);
        for (int i = start; i < end; i++) joints[i].Solve(jointRelax);
    }

    private void ReserveExistingJoints()
    {
        foreach (var bucket in jointColors) bucket?.Clear();
        foreach (var joint in graphJoints)
            if (joint.Color >= 0) ReserveColor(joint.A, joint.B, joint.Color);
    }

    private void AssignJointColors()
    {
        foreach (var joint in graphJoints)
        {
            if (joint.Color < 0)
            {
                joint.Color = AssignColor(joint.A, joint.B);
                ReserveColor(joint.A, joint.B, joint.Color);
            }
            if (joint.IsActive) (jointColors[joint.Color] ??= []).Add(joint);
        }
    }

    private void WarmGraph(Span<Contact> active, float step, bool warm)
    {
        int start = 0;
        for (int stage = -1; stage < Overflow; stage++)
        {
            int color = stage == -1 ? Overflow : stage;
            if (jointColors[color] is { } joints)
                foreach (var joint in joints) joint.PrepareStep(step,warm);
            while (start < active.Length && active[start].Color == color)
            {
                ref var point = ref active[start++];
                if (point.RollingImpulse != 0) point.ApplyRolling(point.RollingImpulse);
                point.Apply(point.Normal * point.Impulse.X + point.Tangent * point.Impulse.Y);
            }
        }
    }

    private void SolveGraph(Span<Contact> active, bool relax)
    {
        if (graphJoints.Count == 0)
        {
            SolveContactStage(active, relax);
            return;
        }
        int start = 0;
        for (int stage = -1; stage < Overflow; stage++)
        {
            int color = stage == -1 ? Overflow : stage;
            if (jointColors[color] is { } joints)
                SolveJointColor(joints, color, relax);
            int end = start;
            while (end < active.Length && active[end].Color == color) end++;
            if (end > start) SolveContactStage(active[start..end], relax, start);
            start = end;
        }
    }
}
