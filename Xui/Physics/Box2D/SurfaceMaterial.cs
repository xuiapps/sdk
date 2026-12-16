// Adapted from Box2D v3.2.0 src/contact.c and src/contact_solver.c.
// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
namespace Xui.Physics.Box2D;

/// <summary>Fixture surface coefficients and tangent speed in metres per second.</summary>
public readonly record struct SurfaceMaterial(float Friction, float Restitution, float RollingResistance = 0, float TangentSpeed = 0, int MaterialId = 0);

public delegate float MixCoefficient(float first, int firstMaterial, float second, int secondMaterial);

public sealed partial class Body
{
    internal SurfaceMaterial Surface => MaterialOverride ?? new(Rigid.Friction, Rigid.Restitution);
}

public sealed partial class World
{
    /// <summary>Optional material mixing functions run during contact preparation on the stepping thread.</summary>
    public MixCoefficient? MixFriction { get; set; }
    public MixCoefficient? MixRestitution { get; set; }

    private SurfaceMaterial ContactMaterial(Body a, Body b)
    {
        var first = a.Surface;
        var second = b.Surface;
        float friction = MixFriction is { } mixF
            ? FiniteNonnegative(mixF(first.Friction,first.MaterialId,second.Friction,second.MaterialId))
            : MathF.Sqrt(first.Friction * second.Friction);
        float restitution = MixRestitution is { } mixR
            ? FiniteNonnegative(mixR(first.Restitution,first.MaterialId,second.Restitution,second.MaterialId))
            : MathF.Max(first.Restitution,second.Restitution);
        return new(friction,restitution,MathF.Max(first.RollingResistance,second.RollingResistance) *
            MathF.Max(a.Radius,b.Radius),first.TangentSpeed + second.TangentSpeed);
    }

    private Dictionary<(Body,Body),float> rollingPrevious = [], rollingCurrent = [];

    public bool SetShapeMaterial(ShapeId id, SurfaceMaterial material)
    {
        if (!fixtureIds.TryGetValue(id,out var fixture)) return false;
        CheckNonnegative(material.Friction);
        CheckNonnegative(material.Restitution);
        CheckNonnegative(material.RollingResistance);
        if (!float.IsFinite(material.TangentSpeed)) throw new ArgumentOutOfRangeException(nameof(material));
        fixture.MaterialOverride = material;
        fixture.Rigid.Wake();
        return true;
    }

    private static void SolveRolling(Span<Contact> group, int stride)
    {
        for (int i = 0; i < group.Length; i += stride)
        {
            ref var c = ref group[i];
            if (c.RollingCoefficient == 0) continue;
            float normal = c.Impulse.X + (stride == 2 ? group[i+1].Impulse.X : 0);
            float cap = c.RollingCoefficient * normal;
            float inertia = c.A.InvInertia + c.B.InvInertia;
            if (inertia == 0) continue;
            float impulse = Math.Clamp(c.RollingImpulse - (c.B.AngularVelocity-c.A.AngularVelocity)/inertia,-cap,cap);
            c.ApplyRolling(impulse-c.RollingImpulse);
            c.RollingImpulse = impulse;
        }
    }

    private partial struct Contact
    {
        internal void ApplyRolling(float impulse)
        {
            A.AngularVelocity -= A.InvInertia * impulse;
            B.AngularVelocity += B.InvInertia * impulse;
        }
    }
}
