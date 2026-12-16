using System.Numerics;
using System.Runtime.InteropServices;
using static System.Numerics.Vector2;

namespace Xui.Physics.Box2DLite;

/// <summary>A single-threaded Box2D-Lite world. Advance it at a fixed timestep.</summary>
public sealed class World
{
    private readonly List<Body> bodies = [];
    private readonly List<int> sweep = [];
    private readonly List<Contact> contacts = [];
    private readonly List<Spring> springs = [];
    private readonly List<Pivot> pivots = [];
    private Dictionary<(Body, Body, int), Vector2> previous = [], current = [];
    private float inverseStep;

    public Vector2 Gravity { get; set; } = new(0, -9.81f);
    public int ContactCount => contacts.Count;
    /// <summary>Whether the two bodies shared a contact during the most recent step.</summary>
    public bool Touching(Body a, Body b)
    {
        foreach (ref readonly var c in CollectionsMarshal.AsSpan(contacts))
            if ((c.A == a && c.B == b) || (c.B == a && c.A == b)) return true;
        return false;
    }

    /// <summary>Creates a box with the given full dimensions. Zero mass creates static scenery.</summary>
    public Body AddBox(Vector2 center, Vector2 size, float mass)
    {
        if (!(size.X > 0 && size.Y > 0 && float.IsFinite(size.LengthSquared())))
            throw new ArgumentOutOfRangeException(nameof(size));
        if (!(mass >= 0 && float.IsFinite(mass))) throw new ArgumentOutOfRangeException(nameof(mass));
        var body = new Body(center, size, mass);
        return Register(body);
    }

    /// <summary>Vertices are counterclockwise offsets from origin; Position is the resulting centre of mass.</summary>
    public Body AddPolygon(Vector2 origin, ReadOnlySpan<Vector2> vertices, float mass)
    {
        if (!(mass >= 0 && float.IsFinite(mass))) throw new ArgumentOutOfRangeException(nameof(mass));
        return Register(new Body(origin, vertices, mass));
    }

    private Body Register(Body body)
    {
        sweep.Add(bodies.Count);
        bodies.Add(body);
        return body;
    }

    /// <summary>Hinges two bodies together at a shared world-space point.</summary>
    public void AddPivot(Body a, Body b, Vector2 anchor)
    {
        if (a == b || !bodies.Contains(a) || !bodies.Contains(b) || a.InvMass + b.InvMass == 0)
            throw new ArgumentException("A pivot requires two bodies in this world, including a dynamic body.");
        pivots.Add(new Pivot(a, b, anchor));
    }

    /// <summary>A damped axial spring between body centres. Stiffness is N/m and damping is N·s/m.</summary>
    public void AddSpring(Body a, Body b, float restLength, float stiffness, float damping)
    {
        if (a == b || !bodies.Contains(a) || !bodies.Contains(b) || a.InvMass + b.InvMass == 0)
            throw new ArgumentException("A spring requires two world bodies including a dynamic body.");
        if (!(restLength > 0 && float.IsFinite(restLength))) throw new ArgumentOutOfRangeException(nameof(restLength));
        if (!(stiffness > 0 && float.IsFinite(stiffness))) throw new ArgumentOutOfRangeException(nameof(stiffness));
        if (!(damping >= 0 && float.IsFinite(damping))) throw new ArgumentOutOfRangeException(nameof(damping));
        springs.Add(new(a, b, restLength, stiffness, damping));
    }

    private readonly record struct Spring(Body A, Body B, float RestLength, float Stiffness, float Damping)
    {
        public void Step(float dt)
        {
            Vector2 delta = B.Position - A.Position;
            float length = delta.Length();
            if (length < 1e-6f) return;
            Vector2 axis = delta / length;
            float relativeSpeed = Dot(B.Velocity - A.Velocity, axis);
            float drag = Damping + dt * Stiffness;
            // Implicit Euler along the instantaneous spring axis.
            float impulse = -dt * (Stiffness * (length - RestLength) + drag * relativeSpeed)
                / (1 + dt * drag * (A.InvMass + B.InvMass));
            A.Velocity -= A.InvMass * impulse * axis;
            B.Velocity += B.InvMass * impulse * axis;
        }
    }

    public void Step(float seconds, int iterations = 10)
    {
        if (!(seconds > 0 && float.IsFinite(1 / seconds))) throw new ArgumentOutOfRangeException(nameof(seconds));
        if (iterations < 1) throw new ArgumentOutOfRangeException(nameof(iterations));
        inverseStep = 1 / seconds;
        contacts.Clear();
        foreach (var b in bodies)
        {
            b.UpdateBounds();
            if (b.InvMass != 0) b.Velocity += Gravity * seconds;
        }

        foreach (var spring in springs) spring.Step(seconds);

        // Insertion sort reuses last step's ordering; moving boxes usually cross few neighbours.
        var order = CollectionsMarshal.AsSpan(sweep);
        for (int i = 1; i < order.Length; i++)
        {
            int id = order[i], j = i;
            while (j > 0 && bodies[order[j - 1]].Min.X > bodies[id].Min.X)
            {
                order[j] = order[j - 1];
                j--;
            }
            order[j] = id;
        }
        for (int i = 0; i < order.Length; i++)
        {
            var a = bodies[order[i]];
            for (int j = i + 1; j < order.Length; j++)
            {
                var b = bodies[order[j]];
                if (b.Min.X > a.Max.X) break;
                if (a.InvMass + b.InvMass == 0 || b.Min.Y > a.Max.Y || a.Min.Y > b.Max.Y) continue;
                if (order[i] < order[j]) Collision.Generate(a, b, this);
                else Collision.Generate(b, a, this);
            }
        }

        var active = CollectionsMarshal.AsSpan(contacts);
        foreach (ref var c in active) c.Apply(c.Normal * c.Impulse.X + c.Tangent * c.Impulse.Y);
        foreach (var pivot in pivots) pivot.Prepare(inverseStep);
        for (int i = 0; i < iterations; i++)
        {
            foreach (ref var c in active) c.Solve();
            foreach (var pivot in pivots) pivot.Solve();
        }
        current.Clear();
        foreach (ref var c in active) current[(c.A, c.B, c.Feature)] = c.Impulse;
        (current, previous) = (previous, current);
        foreach (var b in bodies)
        {
            if (b.InvMass == 0) continue;
            b.Position += b.Velocity * seconds;
            b.Angle += b.AngularVelocity * seconds;
        }
    }

    internal void AddContact(Body a, Body b, Vector2 normal, Vector2 point, float depth, int feature)
    {
        previous.TryGetValue((a, b, feature), out var impulse);
        contacts.Add(new Contact(a, b, point, normal, .2f * inverseStep * MathF.Max(0, depth - .005f), feature, impulse));
    }

    private struct Contact(Body a, Body b, Vector2 point, Vector2 normal, float bias, int feature, Vector2 impulse)
    {
        internal readonly Body A = a, B = b;
        internal readonly int Feature = feature;
        internal readonly Vector2 Normal = normal, Tangent = Body.Perp(normal);
        internal Vector2 Impulse = impulse;
        private readonly Vector2 ra = point - a.Position, rb = point - b.Position;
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

        internal void Solve()
        {
            float vn = Dot(B.SpeedAt(rb) - A.SpeedAt(ra), Normal);
            float next = MathF.Max(0, Impulse.X + (bias - vn) * normalMass);
            Apply((next - Impulse.X) * Normal);
            Impulse.X = next;
            float vt = Dot(B.SpeedAt(rb) - A.SpeedAt(ra), Tangent);
            float limit = friction * next;
            next = Math.Clamp(Impulse.Y - vt * tangentMass, -limit, limit);
            Apply((next - Impulse.Y) * Tangent);
            Impulse.Y = next;
        }
    }
}
