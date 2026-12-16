// Body teardown adapted from Box2D v3.2.0 src/body.c.
// Scalar contact equations adapted from Box2D v3.2.0 src/contact_solver.c.
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-FileCopyrightText: 2026 Erin Catto (contact_solver.c)
// SPDX-License-Identifier: MIT
using System.Numerics;
using System.Runtime.InteropServices;
using static System.Numerics.Vector2;

namespace Xui.Physics.Box2D;

/// <summary>Feature ID in manifold order and solved normal impulse in N·s.</summary>
public readonly record struct ContactImpulse(int FeatureId, float NormalImpulse);

/// <summary>A pair of bodies in registration order.</summary>
public readonly record struct BodyPair(Body A, Body B);

/// <summary>A rigid-body world with optional SIMD and parallel contact solving. Advance it at a fixed timestep.</summary>
public sealed partial class World
{
    private readonly List<Body> bodies = [];
    private readonly BroadPhase broadPhase = new();
    private List<Contact> contacts = [];
    private readonly List<DistanceJoint> springs = [];
    private readonly List<RevoluteJoint> pivots = [];
    private readonly List<PrismaticJoint> sliders = [];
    private readonly List<WheelJoint> wheels = [];
    private readonly HashSet<BodyPair> railPairs = [];
    private Dictionary<(Body, Body, int), Vector2> previous = [], current = [];
    private HashSet<BodyPair> lastManifolds = [], stepManifolds = [];
    private readonly List<BodyPair> began = [], ended = [];
    /// <summary>Pairs that gained a manifold, including speculative points. Valid until the next step.</summary>
    public ReadOnlySpan<BodyPair> BeginContacts => CollectionsMarshal.AsSpan(began);
    /// <summary>Pairs that lost their manifold during the last step. Valid until the next step.</summary>
    public ReadOnlySpan<BodyPair> EndContacts => CollectionsMarshal.AsSpan(ended);
    internal const float SpeculativeDistance = .02f;
    private float inverseStep;
    private Softness dynamicSoftness, staticSoftness;

    public Vector2 Gravity
    {
        get;
        set
        {
            if (value == field) return;
            field = value;
            if (EnableSleep) foreach (var b in bodies) b.Wake();
        }
    } = new(0, -9.81f);
    /// <summary>Also solve supporting contacts during restitution. Native Box2D disables this by default.</summary>
    public bool EnableRestitutionPropagation { get; set; }
    public int ContactCount => contacts.Count;
    /// <summary>Whether the two bodies shared a contact during the most recent step.</summary>
    public bool Touching(Body a, Body b)
    {
        foreach (ref readonly var c in CollectionsMarshal.AsSpan(contacts))
            if (((c.A == a && c.B == b) || (c.B == a && c.A == b)) && c.IsTouching) return true;
        return false;
    }

    /// <summary>Copies the most recent step’s contact impulses for a pair. Returns the number written.
    /// Two slots suffice for any currently supported shape pair. Either body may be passed first.</summary>
    public int GetContactImpulses(Body a, Body b, Span<ContactImpulse> destination)
    {
        int count = 0;
        foreach (ref readonly var contact in CollectionsMarshal.AsSpan(contacts))
        {
            if (count == destination.Length) break;
            if ((contact.A == a && contact.B == b) || (contact.A == b && contact.B == a))
                destination[count++] = new(contact.Feature, contact.Impulse.X);
        }
        return count;
    }

    /// <summary>Creates a box with the given full dimensions. Zero mass creates static scenery.</summary>
    public Body AddBox(Vector2 center, Vector2 size, float mass) => AddBox(center, size, mass, false);

    public Body AddBox(Vector2 center, Vector2 size, float mass, bool isSensor)
    {
        if (!(size.X > 0 && size.Y > 0 && float.IsFinite(size.LengthSquared())))
            throw new ArgumentOutOfRangeException(nameof(size));
        if (!(mass >= 0 && float.IsFinite(mass))) throw new ArgumentOutOfRangeException(nameof(mass));
        var body = new Body(center, size, mass);
        return Register(body, isSensor);
    }

    /// <summary>Vertices are counterclockwise offsets from origin; Position is the resulting centre of mass.</summary>
    public Body AddPolygon(Vector2 origin, ReadOnlySpan<Vector2> vertices, float mass) => AddPolygon(origin, vertices, mass, false);

    public Body AddPolygon(Vector2 origin, ReadOnlySpan<Vector2> vertices, float mass, bool isSensor)
    {
        if (!(mass >= 0 && float.IsFinite(mass))) throw new ArgumentOutOfRangeException(nameof(mass));
        return Register(new Body(origin, vertices, mass), isSensor);
    }

    public Body AddCircle(Vector2 center, float radius, float mass) => AddCircle(center, radius, mass, false);

    public Body AddCircle(Vector2 center, float radius, float mass, bool isSensor) =>
        Register(new Body(center, center, radius, mass), isSensor);

    /// <summary>Cap centres are in world coordinates. Coincident centres create a circle.</summary>
    public Body AddCapsule(Vector2 center1, Vector2 center2, float radius, float mass) => AddCapsule(center1, center2, radius, mass, false);

    public Body AddCapsule(Vector2 center1, Vector2 center2, float radius, float mass, bool isSensor) =>
        Register(new Body(center1, center2, radius, mass), isSensor);

    private Body Register(Body body, bool isSensor)
    {
        body.UpdateBounds();
        body.MeasureExtent();
        broadPhase.Add(new(body.Min, body.Max), body.InvMass != 0);
        body.IsSensor = isSensor;
        if (isSensor) sensors.Add(body);
        body.Owner = this;
        body.DenseIndex = bodies.Count;
        bodies.Add(body);
        AssignId(body);
        topologyChanged = true;
        return body;
    }

    public int BodyCount => bodies.Count;

    /// <summary>Removes a registered body and its joints. Prior-step events remain readable
    /// until Step publishes the corresponding end events. Returns false for a foreign or removed body.</summary>
    public bool RemoveBody(Body body)
    {
        if (body?.Owner != this) return false;
        int index = body.DenseIndex;
        if (EnableSleep)
        {
            foreach (var pair in lastManifolds)
            {
                if (pair.A == body) pair.B.Wake();
                if (pair.B == body) pair.A.Wake();
            }
            foreach (var joint in springs) if (joint.Connects(body)) { joint.A.Wake(); joint.B.Wake(); }
            foreach (var joint in pivots) if (joint.Connects(body)) { joint.A.Wake(); joint.B.Wake(); }
            foreach (var joint in sliders) if (joint.Connects(body)) { joint.A.Wake(); joint.B.Wake(); }
            foreach (var joint in wheels) if (joint.A == body || joint.B == body) { joint.A.Wake(); joint.B.Wake(); }
        }
        if (body.BoundsQueued) changedPoses.Remove(body);
        body.BoundsQueued = false;
        body.Owner = null;
        for (int i = welds.Count - 1; i >= 0; i--)
            if (welds[i].A == body || welds[i].B == body) RemoveJoint(welds[i]);
        bodies.RemoveAt(index);
        for (int i = index; i < bodies.Count; i++) bodies[i].DenseIndex = i;
        RetireId(body.Id);
        topologyChanged = true;
        broadPhase.Remove(index);
        if (body.IsSensor) sensors.Remove(body);
        for (int i = springs.Count - 1; i >= 0; i--)
            if (springs[i].Connects(body)) springs.RemoveAt(i);
        for (int i = pivots.Count - 1; i >= 0; i--)
            if (pivots[i].Connects(body)) pivots.RemoveAt(i);
        for (int i = sliders.Count - 1; i >= 0; i--)
        {
            var rail = sliders[i];
            if (!rail.Connects(body)) continue;
            railPairs.Remove(new(rail.A, rail.B));
            railPairs.Remove(new(rail.B, rail.A));
            sliders.RemoveAt(i);
        }
        for (int i = wheels.Count - 1; i >= 0; i--)
        {
            var rail = wheels[i];
            if (rail.A != body && rail.B != body) continue;
            railPairs.Remove(new(rail.A, rail.B));
            railPairs.Remove(new(rail.B, rail.A));
            wheels.RemoveAt(i);
        }

        // These are last step's solved constraints. Keep survivor impulses and colors warm.
        var span = CollectionsMarshal.AsSpan(contacts);
        int kept = 0;
        for (int i = 0; i < span.Length; i++)
        {
            var c = span[i];
            if (c.A != body && c.B != body) { span[kept++] = c; continue; }
            previous.Remove((c.A, c.B, c.Feature));
            oldColors.Remove((c.A, c.B));
        }
        contacts.RemoveRange(kept, contacts.Count - kept);
        sortedContacts.Clear();
        current.Clear();
        newColors.Clear();
        return true;
    }

    /// <summary>Attaches a wheel at a world-space anchor along a world-space suspension axis.
    /// Frequency is in Hz and maximum drive torque is in N·m.</summary>
    public WheelJoint AddWheel(Body chassis, Body wheel, Vector2 anchor, Vector2 axis,
        float frequency, float dampingRatio, float maxMotorTorque, (float Lower, float Upper)? limits = null)
    {
        if (chassis == wheel || !bodies.Contains(chassis) || !bodies.Contains(wheel) || chassis.InvMass + wheel.InvMass == 0)
            throw new ArgumentException("A wheel joint requires two world bodies including a dynamic body.");
        if (!float.IsFinite(axis.LengthSquared()) || axis.LengthSquared() <= 0) throw new ArgumentOutOfRangeException(nameof(axis));
        if (!float.IsFinite(anchor.X) || !float.IsFinite(anchor.Y)) throw new ArgumentOutOfRangeException(nameof(anchor));
        if (!float.IsFinite(frequency) || frequency <= 0) throw new ArgumentOutOfRangeException(nameof(frequency));
        if (!float.IsFinite(dampingRatio) || dampingRatio < 0) throw new ArgumentOutOfRangeException(nameof(dampingRatio));
        if (!float.IsFinite(maxMotorTorque) || maxMotorTorque < 0) throw new ArgumentOutOfRangeException(nameof(maxMotorTorque));
        if (limits is { } stops && (!float.IsFinite(stops.Lower) || !float.IsFinite(stops.Upper) || stops.Lower > stops.Upper))
            throw new ArgumentOutOfRangeException(nameof(limits));
        var joint = new WheelJoint(chassis, wheel, anchor, Normalize(axis), frequency, dampingRatio, maxMotorTorque, limits);
        wheels.Add(joint);
        railPairs.Add(new(chassis, wheel));
        railPairs.Add(new(wheel, chassis));
        chassis.Wake();
        wheel.Wake();
        return joint;
    }

    /// <summary>Creates a motorized slider at a world-space anchor along a world-space axis.</summary>
    public PrismaticJoint AddPrismatic(Body a, Body b, Vector2 anchor, Vector2 axis,
        float lowerLimit, float upperLimit, float maxMotorForce)
    {
        if (a == b || !bodies.Contains(a) || !bodies.Contains(b) || a.InvMass + b.InvMass == 0)
            throw new ArgumentException("A rail requires two world bodies including a dynamic body.");
        if (!float.IsFinite(axis.LengthSquared()) || axis.LengthSquared() <= 0)
            throw new ArgumentOutOfRangeException(nameof(axis));
        if (!float.IsFinite(anchor.X) || !float.IsFinite(anchor.Y)) throw new ArgumentOutOfRangeException(nameof(anchor));
        if (!float.IsFinite(lowerLimit) || !float.IsFinite(upperLimit) || lowerLimit > upperLimit)
            throw new ArgumentException("Rail limits must be finite and ordered.");
        if (!float.IsFinite(maxMotorForce) || maxMotorForce < 0) throw new ArgumentOutOfRangeException(nameof(maxMotorForce));
        var slider = new PrismaticJoint(a, b, anchor, Normalize(axis), lowerLimit, upperLimit, maxMotorForce);
        sliders.Add(slider);
        railPairs.Add(new(a, b));
        railPairs.Add(new(b, a));
        a.Wake(); b.Wake();
        return slider;
    }

    /// <summary>Hinges two bodies together at a shared world-space point.</summary>
    public void AddPivot(Body a, Body b, Vector2 anchor) => AddRevolute(a, b, anchor);

    /// <summary>Create a hinge with optional torque-limited drive and angular limits in radians.</summary>
    public RevoluteJoint AddRevolute(Body a, Body b, Vector2 anchor, float maxMotorTorque = 0,
        (float Lower, float Upper)? limits = null)
    {
        if (a == b || !bodies.Contains(a) || !bodies.Contains(b) || a.InvMass + b.InvMass == 0)
            throw new ArgumentException("A pivot requires two bodies in this world, including a dynamic body.");
        if (!float.IsFinite(anchor.LengthSquared())) throw new ArgumentOutOfRangeException(nameof(anchor));
        if (!(maxMotorTorque >= 0 && float.IsFinite(maxMotorTorque))) throw new ArgumentOutOfRangeException(nameof(maxMotorTorque));
        if (limits is { } stops && !(stops.Lower >= -MathF.PI && stops.Upper <= MathF.PI && stops.Lower <= stops.Upper))
            throw new ArgumentOutOfRangeException(nameof(limits));
        a.Wake(); b.Wake();
        var joint = new RevoluteJoint(a, b, anchor, maxMotorTorque, limits);
        pivots.Add(joint);
        return joint;
    }

    /// <summary>A damped axial spring between body centres. Stiffness is N/m and damping is N·s/m.</summary>
    public void AddSpring(Body a, Body b, float restLength, float stiffness, float damping)
    {
        if (a == b || !bodies.Contains(a) || !bodies.Contains(b) || a.InvMass + b.InvMass == 0)
            throw new ArgumentException("A spring requires two world bodies including a dynamic body.");
        if (!(restLength > 0 && float.IsFinite(restLength))) throw new ArgumentOutOfRangeException(nameof(restLength));
        if (!(stiffness > 0 && float.IsFinite(stiffness))) throw new ArgumentOutOfRangeException(nameof(stiffness));
        if (!(damping >= 0 && float.IsFinite(damping))) throw new ArgumentOutOfRangeException(nameof(damping));
        a.Wake(); b.Wake();
        float mass = 1 / (a.InvMass + b.InvMass);
        float omega = MathF.Sqrt(stiffness / mass);
        springs.Add(new(a, b, a.Position, b.Position, restLength, omega / MathF.Tau, damping / (2 * mass * omega), null, 0, false));
    }

    /// <summary>Connect two world-space anchors. With no spring, motor or travel limits this is a rigid rod.
    /// Positive motor speed pays out line, and negative speed reels it in.</summary>
    public DistanceJoint AddDistance(Body a, Body b, Vector2 anchorA, Vector2 anchorB, float restLength,
        float frequency = 0, float dampingRatio = 0, (float Min, float Max)? limits = null, float maxMotorForce = 0)
    {
        if (a == b || !bodies.Contains(a) || !bodies.Contains(b) || a.InvMass + b.InvMass == 0)
            throw new ArgumentException("Distance joints require two registered bodies including a dynamic body.");
        if (!float.IsFinite(anchorA.LengthSquared()) || !float.IsFinite(anchorB.LengthSquared())) throw new ArgumentException("Anchors must be finite.");
        if (!(restLength > 0 && float.IsFinite(restLength))) throw new ArgumentOutOfRangeException(nameof(restLength));
        if (!(frequency >= 0 && float.IsFinite(frequency))) throw new ArgumentOutOfRangeException(nameof(frequency));
        if (!(dampingRatio >= 0 && float.IsFinite(dampingRatio))) throw new ArgumentOutOfRangeException(nameof(dampingRatio));
        if (!(maxMotorForce >= 0 && float.IsFinite(maxMotorForce))) throw new ArgumentOutOfRangeException(nameof(maxMotorForce));
        if (limits is { } stops && !(stops.Min > 0 && stops.Max > stops.Min && float.IsFinite(stops.Max)))
            throw new ArgumentOutOfRangeException(nameof(limits));
        var joint = new DistanceJoint(a, b, anchorA, anchorB, restLength, frequency, dampingRatio, limits, maxMotorForce,
            limits == null && frequency == 0 && maxMotorForce == 0);
        springs.Add(joint);
        a.Wake(); b.Wake();
        return joint;
    }

    public void Step(float seconds, int iterations = 1)
    {
        if (!(seconds > 0 && float.IsFinite(1 / seconds))) throw new ArgumentOutOfRangeException(nameof(seconds));
        if (iterations < 1) throw new ArgumentOutOfRangeException(nameof(iterations));
        crossings.Clear();
        moves.Clear();
        hits.Clear();
        LastWideBatchCount = 0;
        eightBatches = 0;
        LastParallelStageCount = 0;
        if (EnableSleep && CanRemainAsleep())
        {
            began.Clear();
            ended.Clear();
            return;
        }
        inverseStep = 1 / seconds;
        float frequency = MathF.Min(ContactHertz, .125f * inverseStep);
        dynamicSoftness = Softness.Create(frequency, ContactDampingRatio, seconds);
        staticSoftness = Softness.Create(2 * frequency, ContactDampingRatio, seconds);
        contacts.Clear();
        SyncQueryBounds();
        began.Clear();
        ended.Clear();
        stepManifolds.Clear();
        foreach (var (a, b) in broadPhase.FindPairs())
        {
            var pair = new BodyPair(bodies[a], bodies[b]);
            if (pair.A.IsSensor || pair.B.IsSensor || !pair.A.Filter.Allows(pair.B.Filter) || railPairs.Contains(pair)) continue;
            int before = contacts.Count;
            PolygonContacts.Generate(pair.A, pair.B, this);
            if (contacts.Count == before) continue;
            stepManifolds.Add(pair);
            if (pair.A.FilterChanged || pair.B.FilterChanged || !lastManifolds.Contains(pair)) began.Add(pair);
        }
        foreach (var pair in lastManifolds)
            if (pair.A.FilterChanged || pair.B.FilterChanged || !stepManifolds.Contains(pair)) ended.Add(pair);
        (lastManifolds, stepManifolds) = (stepManifolds, lastManifolds);

        if (EnableSleep) PrepareIslands();
        OrderContactsByColor();
        foreach (var body in bodies) body.FilterChanged = false;
        foreach (var b in bodies)
            if (b.IsAwake) b.IntegrateLoads(Gravity, seconds);
        foreach (var spring in springs) if (spring.IsActive) spring.Prepare(seconds, EnableWarmStarting);
        int awakeCount = EnableSleep ? PartitionSleepingContacts() : contacts.Count;
        var active = CollectionsMarshal.AsSpan(contacts)[..awakeCount];
        foreach (ref var c in active) c.Apply(c.Normal * c.Impulse.X + c.Tangent * c.Impulse.Y);
        foreach (var pivot in pivots) if (pivot.IsActive) pivot.Prepare(seconds, EnableWarmStarting);
        foreach (var slider in sliders) if (slider.IsActive) slider.Prepare(seconds, EnableWarmStarting);
        foreach (var weld in welds) if (weld.IsActive) weld.Prepare(seconds, EnableWarmStarting);
        foreach (var wheel in wheels) if (wheel.IsActive) wheel.Prepare(seconds, EnableWarmStarting);
        for (int i = 0; i < iterations; i++)
        {
            SolveContactStage(active, relax: false);
            foreach (var weld in welds) if (weld.IsActive) weld.Solve(relax: false);
            foreach (var pivot in pivots) if (pivot.IsActive) pivot.Solve(relax: false);
            foreach (var slider in sliders) if (slider.IsActive) slider.Solve(relax: false);
            foreach (var wheel in wheels) if (wheel.IsActive) wheel.Solve(relax: false);
            foreach (var spring in springs) if (spring.IsActive) spring.Solve(relax: false);
        }
        bool hasBullet = false;
        foreach (var b in bodies)
        {
            if (b.InMotion) LimitSpeed(b);
            hasBullet |= b.IsBullet;
            b.MotionFraction = b.IsAwake ? StaticSweep(b, b.Velocity * seconds, b.AngularVelocity * seconds) : 1;
        }
        if (EnableContinuous && hasBullet) ClipMovingPairs(seconds);
        if (EnableContinuous && sensors.Count != 0) SweepSensors(seconds);
        foreach (var b in bodies)
        {
            b.WasAwake = b.IsAwake;
            if (!b.InMotion) continue;
            Vector2 delta = b.Velocity * seconds;
            float fraction = b.MotionFraction;
            b.Position += fraction * delta;
            b.Angle += fraction * (b.AngularVelocity * seconds);
            if (!b.IsKinematic) b.FinishLoads(Gravity, seconds);
        }
        SolveContactStage(active, relax: true);
        foreach (var weld in welds) if (weld.IsActive) weld.Solve(relax: true);
        foreach (var pivot in pivots) if (pivot.IsActive) pivot.Solve(relax: true);
        foreach (var slider in sliders) if (slider.IsActive) slider.Solve(relax: true);
        foreach (var wheel in wheels) if (wheel.IsActive) wheel.Solve(relax: true);
        foreach (var spring in springs) if (spring.IsActive) spring.Solve(relax: true);
        bool hasRestitution = false;
        foreach (ref readonly var c in active) hasRestitution |= c.Restitution > 0;
        if (hasRestitution)
            for (int pass = 0; pass < 2; pass++)
                foreach (ref var c in active)
                    if (EnableRestitutionPropagation || c.Restitution > 0) c.ApplyRestitution(inverseStep, RestitutionThreshold);
        PublishHits(active);
        current.Clear();
        foreach (ref var c in CollectionsMarshal.AsSpan(contacts)) current[(c.A, c.B, c.Feature)] = c.Impulse;
        (current, previous) = (previous, current);
        topologyChanged = false;
        if (EnableSleep) FinishIslands(seconds);
        PublishMoves();
        if (sensors.Count > 0 || lastOverlaps.Count > 0 || exits.Count > 0) UpdateSensors();
    }

    internal void AddContact(Body a, Body b, Vector2 normal, Vector2 point, float separation, int feature)
    {
        Vector2 impulse = default;
        if (EnableWarmStarting && !a.FilterChanged && !b.FilterChanged) previous.TryGetValue((a, b, feature), out impulse);
        var softness = a.InvMass == 0 || b.InvMass == 0 ? staticSoftness : dynamicSoftness;
        contacts.Add(new Contact(a, b, point, normal, separation, feature, impulse, softness, ContactPushSpeed));
    }

    private partial struct Contact(Body a, Body b, Vector2 point, Vector2 normal, float separation, int feature, Vector2 impulse, Softness softness, float pushSpeed)
    {
        internal readonly Body A = a, B = b;
        internal readonly int Feature = feature;
        internal int Color;
        internal readonly Vector2 Normal = normal, Tangent = Body.Perp(normal);
        internal Vector2 Impulse = impulse;
        private readonly Vector2 ra = point - a.Position, rb = point - b.Position;
        internal bool IsTouching => separation <= 0 || Impulse.X > 0;
        private readonly Vector2 initialDelta = b.Position - a.Position;
        private readonly float angleA = a.Angle, angleB = b.Angle;
        internal readonly float Restitution = MathF.Max(a.Restitution, b.Restitution);
        private readonly float approachSpeed = Dot(b.SpeedAt(point - b.Position) - a.SpeedAt(point - a.Position), normal);
        private float compression = impulse.X, recovered;
        private readonly float friction = MathF.Sqrt(a.Friction * b.Friction);
        private readonly float normalMass = Mass(a, b, point, normal);
        private readonly float tangentMass = Mass(a, b, point, Body.Perp(normal));

        private static float Mass(Body a, Body b, Vector2 p, Vector2 axis)
        {
            float armA = Body.Cross(p - a.Position, axis), armB = Body.Cross(p - b.Position, axis);
            return 1 / (a.InvMass + b.InvMass + a.InvInertia * armA * armA + b.InvInertia * armB * armB);
        }

        internal void Apply(Vector2 delta)
        {
            A.Apply(-delta, ra);
            B.Apply(delta, rb);
        }

        internal void ApplyRestitution(float invStep, float threshold)
        {
            bool armed = Restitution > 0 && approachSpeed < -threshold && compression > 0;
            float bias = armed ? Restitution * approachSpeed : MathF.Max(0, CurrentSeparation() * invStep);
            float speed = Dot(B.SpeedAt(rb) - A.SpeedAt(ra), Normal);
            float change = MathF.Max(-Impulse.X, -normalMass * (speed + bias));
            float approach = Math.Clamp(-normalMass * speed, 0, MathF.Max(0, change));
            if (armed)
            {
                float allowance = Restitution * (compression + approach) - recovered;
                change = MathF.Min(change, approach + MathF.Max(0, allowance));
            }
            Impulse.X += change;
            compression += approach;
            recovered += change - approach;
            Apply(change * Normal);
        }

        private static Vector2 RotateDelta(Vector2 arm, float angle)
        {
            var (sin, cos) = MathF.SinCos(angle);
            return (cos - 1) * arm + sin * Body.Perp(arm);
        }

        private float CurrentSeparation()
        {
            Vector2 delta = B.Position - A.Position - initialDelta;
            delta += RotateDelta(rb, B.Angle - angleB) - RotateDelta(ra, A.Angle - angleA);
            return separation + Dot(delta, Normal);
        }

        internal void SolveNormal(float invStep, bool relax)
        {
            float s = relax ? CurrentSeparation() : separation;
            float vn = Dot(B.SpeedAt(rb) - A.SpeedAt(ra), Normal);
            float bias = s > 0 ? s * invStep : (relax ? 0 : MathF.Max(softness.MassScale * softness.BiasRate * s, -pushSpeed));
            bool soft = !relax && s <= 0;
            float change = -normalMass * ((soft ? softness.MassScale : 1) * vn + bias)
                - (soft ? softness.ImpulseScale * Impulse.X : 0);
            float next = MathF.Max(0, Impulse.X + change);
            compression += next - Impulse.X;
            Apply((next - Impulse.X) * Normal);
            Impulse.X = next;
        }

        internal void SolveFriction()
        {
            float vt = Dot(B.SpeedAt(rb) - A.SpeedAt(ra), Tangent);
            float limit = friction * Impulse.X;
            float next = Math.Clamp(Impulse.Y - vt * tangentMass, -limit, limit);
            Apply((next - Impulse.Y) * Tangent);
            Impulse.Y = next;
        }
    }
}
