// Ported from Box2D v3.2.0 src/mover_joint.c and src/joint.c.
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-License-Identifier: MIT
using System.Numerics;

namespace Xui.Physics.Box2D;

/// <summary>Drive relative translation with separate world X and Y force limits.</summary>
public sealed class MoverJoint : AnchoredJoint
{
    private Vector2 speed, limit, impulse;
    private float mass, dt;
    internal MoverJoint(Body a, Body b) : base(a,b,a.Position,b.Position) { }
    public Vector2 Force => dt > 0 ? impulse/dt : default;
    public void SetDrive(Vector2 velocity, Vector2 maximumForce)
    {
        if (!float.IsFinite(velocity.LengthSquared()) || maximumForce.X < 0 || maximumForce.Y < 0 ||
            !float.IsFinite(maximumForce.LengthSquared())) throw new ArgumentOutOfRangeException(nameof(maximumForce));
        speed = velocity;
        limit = maximumForce;
        WakePair();
    }
    internal override void Prepare(float seconds, bool warm)
    {
        dt = seconds;
        mass = 1/(A.InvMass+B.InvMass);
        if (!warm) impulse = default;
        Apply(impulse,default,default);
    }
    internal override void Solve(bool relax)
    {
        var old = impulse;
        impulse = Vector2.Clamp(old-mass*(B.Velocity-A.Velocity-speed),-dt*limit,dt*limit);
        Apply(impulse-old,default,default);
    }
}

/// <summary>Prevent collisions until the last suppressing joint between the bodies is removed.</summary>
public sealed class FilterJoint : AnchoredJoint
{
    internal FilterJoint(Body a, Body b) : base(a,b,a.Position,b.Position) { }
    internal override void Prepare(float seconds, bool warm) { }
    internal override void Solve(bool relax) { }
}

public sealed partial class World
{
    public MoverJoint AddMover(Body a, Body b, Vector2 targetVelocity, Vector2 maximumForce)
    {
        CheckDriveBodies(a,b,default,default);
        var joint = new MoverJoint(a,b);
        joint.SetDrive(targetVelocity,maximumForce);
        return RegisterDrive(joint);
    }
    public FilterJoint AddFilterJoint(Body a, Body b)
    {
        CheckDriveBodies(a,b,default,default);
        return RegisterDrive(new FilterJoint(a,b));
    }
}
