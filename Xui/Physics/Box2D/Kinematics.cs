// Body modes and target transforms adapted from Box2D v3.2.0 src/body.c.
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-License-Identifier: MIT
using System.Numerics;

namespace Xui.Physics.Box2D;

public enum BodyType { Static, Kinematic, Dynamic }

public sealed partial class Body
{
    internal bool IsKinematic { get; set; }
    public BodyType Type => IsKinematic ? BodyType.Kinematic : InvMass > 0 ? BodyType.Dynamic : BodyType.Static;
    internal bool InMotion => IsAwake || (IsKinematic && (Velocity != default || AngularVelocity != 0));

    /// <summary>Set prescribed velocities to reach a kinematic pose over the next interval.</summary>
    public void SetTargetTransform(Vector2 center, float angle, float seconds)
    {
        if (!IsKinematic) throw new InvalidOperationException("A target transform requires a kinematic body.");
        if (!float.IsFinite(center.LengthSquared()) || !float.IsFinite(angle) || !(seconds > 0 && float.IsFinite(1 / seconds)))
            throw new ArgumentOutOfRangeException(nameof(seconds));
        Velocity = (center - Position) / seconds;
        AngularVelocity = MathF.IEEERemainder(angle - Angle, MathF.Tau) / seconds;
    }
}

public sealed partial class World
{
    public Body AddKinematicBox(Vector2 center, Vector2 size, bool isSensor = false) =>
        Prescribe(AddBox(center, size, 0, isSensor));
    public Body AddKinematicCircle(Vector2 center, float radius, bool isSensor = false) =>
        Prescribe(AddCircle(center, radius, 0, isSensor));
    public Body AddKinematicCapsule(Vector2 a, Vector2 b, float radius, bool isSensor = false) =>
        Prescribe(AddCapsule(a, b, radius, 0, isSensor));
    public Body AddKinematicPolygon(Vector2 origin, ReadOnlySpan<Vector2> vertices, bool isSensor = false) =>
        Prescribe(AddPolygon(origin, vertices, 0, isSensor));

    private static Body Prescribe(Body body)
    {
        body.IsKinematic = true;
        return body;
    }
}
