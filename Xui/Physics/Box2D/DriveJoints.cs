// Ported from Box2D v3.2.0 src/motor_joint.c and src/pogo_joint.c.
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-License-Identifier: MIT
using System.Numerics;

namespace Xui.Physics.Box2D;

public abstract class AnchoredJoint : Joint
{
    private Body first, second;
    private Vector2 localA, localB;
    private protected AnchoredJoint(Body a, Body b, Vector2 anchorA, Vector2 anchorB)
    {
        first = a;
        second = b;
        localA = Vector2.Transform(anchorA-a.Position,Matrix3x2.CreateRotation(-a.Angle));
        localB = Vector2.Transform(anchorB-b.Position,Matrix3x2.CreateRotation(-b.Angle));
    }
    internal override Body A => first;
    internal override Body B => second;
    private protected Vector2 ArmA => A.RotateLocal(localA);
    private protected Vector2 ArmB => B.RotateLocal(localB);
    public override Vector2 AnchorA => A.Position + ArmA;
    public override Vector2 AnchorB => B.Position + ArmB;
    internal override Joint CloneFor(Body a, Body b)
    {
        var c = (AnchoredJoint)MemberwiseClone();
        c.first = a;
        c.second = b;
        return c;
    }
    internal override void ShiftCenter(Body body, Vector2 shift)
    {
        if (A == body) localA -= shift;
        else localB -= shift;
    }

    private protected void Apply(Vector2 impulse, Vector2 ra, Vector2 rb)
    {
        A.Apply(-impulse,ra);
        B.Apply(impulse,rb);
    }
    private protected void WakePair() { A.Wake(); B.Wake(); }
}

/// <summary>Relative linear and angular velocity drives with independently limited anchor springs.</summary>
public sealed class MotorJoint : AnchoredJoint
{
    private readonly float referenceAngle;
    private Vector2 targetSpeed, velocityImpulse, springImpulse;
    private float targetSpin, velocityTorque, springTorque, forceLimit, torqueLimit;
    private float linearHz, angularHz, damping, springForceLimit, springTorqueLimit;
    private float dt, angularMass;
    private Softness linear, angular;

    internal MotorJoint(Body a, Body b, Vector2 anchorA, Vector2 anchorB) : base(a,b,anchorA,anchorB)
        => referenceAngle = b.Angle-a.Angle;

    public void SetVelocityDrive(Vector2 speed, float spin, float maximumForce, float maximumTorque)
    {
        if (!float.IsFinite(speed.LengthSquared()) || !float.IsFinite(spin)) throw new ArgumentOutOfRangeException(nameof(speed));
        World.CheckNonnegative(maximumForce); World.CheckNonnegative(maximumTorque);
        targetSpeed = speed; targetSpin = spin;
        forceLimit = maximumForce; torqueLimit = maximumTorque;
        velocityImpulse = default; velocityTorque = 0;
        WakePair();
    }

    public void SetSpringDrive(float linearHertz, float angularHertz, float dampingRatio, float maximumForce, float maximumTorque)
    {
        World.CheckNonnegative(linearHertz); World.CheckNonnegative(angularHertz);
        World.CheckNonnegative(dampingRatio); World.CheckNonnegative(maximumForce); World.CheckNonnegative(maximumTorque);
        linearHz = linearHertz; angularHz = angularHertz; damping = dampingRatio;
        springForceLimit = maximumForce; springTorqueLimit = maximumTorque;
        springImpulse = default; springTorque = 0;
        WakePair();
    }

    public Vector2 Force => dt > 0 ? (velocityImpulse + springImpulse)/dt : default;
    public float Torque => dt > 0 ? (velocityTorque + springTorque)/dt : 0;

    internal override void Prepare(float seconds, bool warm)
    {
        dt = seconds;
        float inv = A.InvInertia + B.InvInertia;
        angularMass = inv > 0 ? 1/inv : 0;
        linear = Softness.Create(linearHz,damping,dt);
        angular = Softness.Create(angularHz,damping,dt);
        if (!warm)
        {
            velocityImpulse = springImpulse = default;
            velocityTorque = springTorque = 0;
        }
        Apply(velocityImpulse + springImpulse,ArmA,ArmB);
        Spin(velocityTorque + springTorque);
    }

    internal override void Solve(bool relax)
    {
        if (angularHz > 0 && springTorqueLimit > 0)
        {
            float angle = MathF.IEEERemainder(B.Angle-A.Angle-referenceAngle,MathF.Tau);
            float speed = B.AngularVelocity-A.AngularVelocity + angular.BiasRate*angle;
            ApplySpin(ref springTorque,-angular.MassScale*angularMass*speed-angular.ImpulseScale*springTorque,springTorqueLimit);
        }
        if (torqueLimit > 0) ApplySpin(ref velocityTorque,-angularMass*(B.AngularVelocity-A.AngularVelocity-targetSpin),torqueLimit);
        var ra = ArmA;
        var rb = ArmB;
        if (linearHz > 0 && springForceLimit > 0)
        {
            var speed = B.SpeedAt(rb)-A.SpeedAt(ra)+linear.BiasRate*(B.Position-A.Position+rb-ra);
            var change = -linear.MassScale*MassTimes(speed,ra,rb)-linear.ImpulseScale*springImpulse;
            ApplyLimited(ref springImpulse,change,springForceLimit,ra,rb);
        }
        if (forceLimit > 0)
        {
            var speed = B.SpeedAt(rb)-A.SpeedAt(ra)-targetSpeed;
            ApplyLimited(ref velocityImpulse,-MassTimes(speed,ra,rb),forceLimit,ra,rb);
        }
    }

    private Vector2 MassTimes(Vector2 v, Vector2 a, Vector2 b)
    {
        float m = A.InvMass+B.InvMass;
        float xx = m+A.InvInertia*a.Y*a.Y+B.InvInertia*b.Y*b.Y;
        float yy = m+A.InvInertia*a.X*a.X+B.InvInertia*b.X*b.X;
        float xy = -A.InvInertia*a.X*a.Y-B.InvInertia*b.X*b.Y;
        return new Vector2(yy*v.X-xy*v.Y,xx*v.Y-xy*v.X)/(xx*yy-xy*xy);
    }

    private void ApplyLimited(ref Vector2 total, Vector2 change, float force, Vector2 ra, Vector2 rb)
    {
        var old = total;
        total += change;
        float max = dt*force;
        if (total.LengthSquared() > max*max) total = max*Vector2.Normalize(total);
        Apply(total-old,ra,rb);
    }
    private void ApplySpin(ref float total, float delta, float limit)
    {
        float old = total;
        total = Math.Clamp(old+delta,-dt*limit,dt*limit);
        Spin(total-old);
    }
    private void Spin(float impulse)
    {
        if (A.InvMass > 0) A.AngularVelocity -= A.InvInertia*impulse;
        if (B.InvMass > 0) B.AngularVelocity += B.InvInertia*impulse;
    }
}

/// <summary>Force-limited character suspension. The contact normal is world-space and the height axis follows body B.</summary>
public sealed class PogoJoint : AnchoredJoint
{
    private readonly Vector2 normal, localAxis;
    private readonly float hertz, damping, tension, compression;
    private float restLength, mass, dt;
    public float Impulse { get; private set; }
    public float SpringSpeed { get; private set; }
    public float RestLength
    {
        get => restLength;
        set { World.CheckNonnegative(value); restLength = value; WakePair(); }
    }
    public float Length => Vector2.Dot(B.RotateLocal(localAxis),AnchorB-AnchorA);
    internal PogoJoint(Body a, Body b, Vector2 anchorA, Vector2 anchorB, Vector2 normal, Vector2 axis,
        float length, float hertz, float damping, float tension, float compression) : base(a,b,anchorA,anchorB)
    {
        this.normal = normal;
        localAxis = Vector2.Transform(axis,Matrix3x2.CreateRotation(-b.Angle));
        this.hertz = hertz; this.damping = damping; restLength = length;
        this.tension = tension; this.compression = compression;
    }
    internal override void Prepare(float seconds, bool warm)
    {
        dt = seconds;
        float ca = Body.Cross(ArmA,normal), cb = Body.Cross(ArmB,normal);
        float inv = A.InvMass+B.InvMass+A.InvInertia*ca*ca+B.InvInertia*cb*cb;
        mass = inv > 0 ? 1/inv : 0;
        if (!warm || hertz == 0) Impulse = 0;
        Apply(Impulse*normal,ArmA,ArmB);
    }
    internal override void Solve(bool relax)
    {
        if (hertz == 0) return;
        var ra = ArmA;
        var rb = ArmB;
        float bias = 0;
        if (!relax)
        {
            float omega = MathF.Tau*hertz, h = dt*omega;
            SpringSpeed = (SpringSpeed-omega*h*(Length-restLength))/(1+2*damping*h+h*h);
            bias = -SpringSpeed;
        }
        float speed = Vector2.Dot(normal,B.SpeedAt(rb)-A.SpeedAt(ra));
        float old = Impulse;
        Impulse = Math.Clamp(old-mass*(speed+bias),-dt*tension,dt*compression);
        Apply((Impulse-old)*normal,ra,rb);
    }
}

public sealed partial class World
{
    internal static void CheckNonnegative(float value) => FiniteNonnegative(value);
    public MotorJoint AddMotor(Body a, Body b, Vector2 anchorA, Vector2 anchorB)
    {
        CheckDriveBodies(a,b,anchorA,anchorB);
        return RegisterDrive(new MotorJoint(a,b,anchorA,anchorB));
    }

    public PogoJoint AddPogo(Body a, Body b, Vector2 anchorA, Vector2 anchorB, Vector2 normal, Vector2 heightAxis,
        float restLength, float hertz, float damping, float maxTension, float maxCompression)
    {
        CheckDriveBodies(a,b,anchorA,anchorB);
        if (!(MathF.Abs(normal.LengthSquared()-1)<.001f && MathF.Abs(heightAxis.LengthSquared()-1)<.001f))
            throw new ArgumentException("Supply unit axes.");
        CheckNonnegative(restLength); CheckNonnegative(hertz); CheckNonnegative(damping);
        CheckNonnegative(maxTension); CheckNonnegative(maxCompression);
        return RegisterDrive(new PogoJoint(a,b,anchorA,anchorB,normal,heightAxis,restLength,hertz,damping,maxTension,maxCompression));
    }

    private void CheckDriveBodies(Body a, Body b, Vector2 anchorA, Vector2 anchorB)
    {
        if (a == b || a?.Owner != this || b?.Owner != this || a.InvMass+b.InvMass == 0 ||
            !float.IsFinite(anchorA.LengthSquared()) || !float.IsFinite(anchorB.LengthSquared()))
            throw new ArgumentException("Supply registered bodies, including a dynamic body, and finite anchors.");
    }
    private T RegisterDrive<T>(T joint) where T : Joint
    {
        graphJoints.Add(joint);
        islandsDirty = true;
        railPairs.Add(new(joint.A,joint.B)); railPairs.Add(new(joint.B,joint.A));
        joint.A.Wake(); joint.B.Wake();
        return joint;
    }
}
