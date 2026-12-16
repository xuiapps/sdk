// Adapted from Box2D v3.2.0 src/solver.h.
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-License-Identifier: MIT
namespace Xui.Physics.Box2D;

internal readonly record struct Softness(float BiasRate, float MassScale, float ImpulseScale)
{
    internal static Softness Create(float frequency, float damping, float step)
    {
        if (frequency == 0) return default;
        float omega = 2 * MathF.PI * frequency;
        float a1 = 2 * damping + step * omega;
        float a2 = step * omega * a1;
        float a3 = 1 / (1 + a2);
        return new(omega / a1, a2 * a3, a3);
    }
}
