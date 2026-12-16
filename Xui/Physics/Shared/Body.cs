using System.Numerics;

#if BOX2D_LITE
namespace Xui.Physics.Box2DLite;
#else
namespace Xui.Physics.Box2D;
#endif

/// <summary>A convex rigid body. Lengths are metres, angles radians and mass kilograms.</summary>
public sealed partial class Body
{
    internal Body(Vector2 center, Vector2 size, float mass)
    {
        Position = center;
        HalfSize = size * .5f;
        if (mass > 0)
        {
            InvMass = 1 / mass;
            InvInertia = 12 * InvMass / size.LengthSquared();
        }
    }

    internal Body(Vector2 origin, ReadOnlySpan<Vector2> vertices, float mass)
    {
        if (vertices.Length is < 3 or > 32)
            throw new ArgumentException("Supply 3 to 32 counterclockwise convex vertices.", nameof(vertices));
        float twiceArea = 0;
        Vector2 centroid = default;
        for (int i = 0; i < vertices.Length; i++)
        {
            Vector2 a = vertices[i], b = vertices[(i + 1) % vertices.Length];
            for (int j = 0; j < vertices.Length; j++)
                if (j != i && j != (i + 1) % vertices.Length && !(Cross(b - a, vertices[j] - a) > 0))
                    throw new ArgumentException("Vertices must form a strictly convex counterclockwise polygon.", nameof(vertices));
            a -= vertices[0];
            b -= vertices[0];
            float cross = Cross(a, b);
            twiceArea += cross;
            centroid += (a + b) * cross;
        }
        centroid = vertices[0] + centroid / (3 * twiceArea);
        if (!float.IsFinite(centroid.LengthSquared()) || !(twiceArea > 0 && float.IsFinite(twiceArea)))
            throw new ArgumentOutOfRangeException(nameof(vertices));
        Position = origin + centroid;
        local = vertices.ToArray();
        localNormals = new Vector2[local.Length];
        corners = new Vector2[local.Length];
        normals = new Vector2[local.Length];
        float inertia = 0;
        for (int i = 0; i < local.Length; i++)
        {
            Vector2 a = vertices[i] - centroid, b = vertices[(i + 1) % local.Length] - centroid;
            local[i] = a;
            Vector2 edge = a - b;
            localNormals[i] = Perp(edge) / edge.Length();
            HalfSize = Vector2.Max(HalfSize, Vector2.Abs(a));
            inertia += Cross(a, b) * (a.LengthSquared() + Vector2.Dot(a, b) + b.LengthSquared());
        }
        if (!(inertia > 0 && float.IsFinite(inertia))) throw new ArgumentOutOfRangeException(nameof(vertices));
        if (mass > 0)
        {
            InvMass = 1 / mass;
            InvInertia = 6 * twiceArea / (mass * inertia);
        }
    }

    private readonly Vector2[]? local, localNormals;
#if BOX2D_LITE
    private readonly Vector2[]? corners, normals;
#else
    private Vector2[]? corners, normals;
#endif
    /// <summary>Core vertices relative to the centre of mass, or empty for a box.</summary>
    public ReadOnlySpan<Vector2> Vertices => local;
    internal int CornerCount => local?.Length ?? 4;

    internal Vector2 Corner(int i)
    {
        if (corners != null) return corners[i];
        return Position + (i is 1 or 2 ? HalfSize.X : -HalfSize.X) * X
            + (i >= 2 ? HalfSize.Y : -HalfSize.Y) * Y;
    }

    internal Vector2 Normal(int i) => normals != null ? normals[i] : i switch { 0 => -Y, 1 => X, 2 => Y, _ => -X };

    public Vector2 HalfSize { get; }
    partial void PoseChanged();
    public Vector2 Position
    {
        get;
        set { if (field != value) { field = value; PoseChanged(); } }
    }
    public float Angle
    {
        get;
        set { if (field != value) { field = value; PoseChanged(); } }
    }
    public Vector2 Velocity { get; set; }
    public float AngularVelocity { get; set; }
    public float Friction
    {
        get;
        set => field = value >= 0 && float.IsFinite(value) ? value : throw new ArgumentOutOfRangeException(nameof(value));
    } = .5f;
#if BOX2D_LITE
    internal readonly float InvMass, InvInertia;
#else
    internal float InvMass, InvInertia;
#endif
    internal Vector2 X, Y, Min, Max;

    internal void UpdateBounds()
    {
        var (sin, cos) = MathF.SinCos(Angle);
        X = new(cos, sin);
        Y = new(-sin, cos);
        if (local != null)
        {
            Min = new(float.PositiveInfinity);
            Max = new(float.NegativeInfinity);
            for (int i = 0; i < local.Length; i++)
            {
                Vector2 v = local[i];
                corners![i] = Position + v.X * X + v.Y * Y;
                Vector2 n = localNormals![i];
                normals![i] = n.X * X + n.Y * Y;
                Min = Vector2.Min(Min, corners[i]);
                Max = Vector2.Max(Max, corners[i]);
            }
#if !BOX2D_LITE
            Min -= new Vector2(Radius);
            Max += new Vector2(Radius);
#endif
            return;
        }
        var radius = Vector2.Abs(X) * HalfSize.X + Vector2.Abs(Y) * HalfSize.Y;
        Min = Position - radius;
        Max = Position + radius;
    }

    internal static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;
    internal static Vector2 Perp(Vector2 v) => new(-v.Y, v.X);
    internal Vector2 SpeedAt(Vector2 radius) => Velocity + AngularVelocity * Perp(radius);
    internal void Apply(Vector2 impulse, Vector2 radius)
    {
        if (InvMass == 0) return;
        Velocity += InvMass * impulse;
        AngularVelocity += InvInertia * Cross(radius, impulse);
    }
}
