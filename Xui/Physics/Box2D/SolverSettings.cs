// Adapted from Box2D v3.2.0 src/solver.c and src/physics_world.c.
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-License-Identifier: MIT
using System.Numerics;

namespace Xui.Physics.Box2D;

public sealed partial class World
{
    public bool EnableWarmStarting { get; set; } = true;
    public float RestitutionThreshold { get; set => field = FiniteNonnegative(value); } = 1;
    public float ContactHertz { get; set => field = FiniteNonnegative(value); } = 30;
    public float ContactDampingRatio { get; set => field = FiniteNonnegative(value); } = 10;
    public float ContactPushSpeed { get; set => field = FiniteNonnegative(value); } = 3;

    /// <summary>Maximum translational speed in m/s. Unbounded by default for existing high-speed scenes.</summary>
    public float MaxLinearSpeed
    {
        get;
        set => field = value > 0 ? value : throw new ArgumentOutOfRangeException(nameof(value));
    } = float.PositiveInfinity;

    private static float FiniteNonnegative(float value) =>
        value >= 0 && float.IsFinite(value) ? value : throw new ArgumentOutOfRangeException(nameof(value));

    internal void LimitSpeed(Body body)
    {
        float speedSquared = body.Velocity.LengthSquared();
        if (speedSquared > MaxLinearSpeed * MaxLinearSpeed)
            body.Velocity *= MaxLinearSpeed / MathF.Sqrt(speedSquared);
    }
}
