using System.Numerics;

namespace Xui.Physics.Box2D;

/// <summary>A rectangular rigid body. Lengths are metres, angles radians and mass kilograms.</summary>
public sealed class Body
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

    public Vector2 HalfSize { get; }
    public Vector2 Position { get; set; }
    public float Angle { get; set; }
    public Vector2 Velocity { get; set; }
    public float AngularVelocity { get; set; }
    public float Friction
    {
        get;
        set => field = value >= 0 && float.IsFinite(value) ? value : throw new ArgumentOutOfRangeException(nameof(value));
    } = .5f;
    internal readonly float InvMass, InvInertia;
    internal Vector2 X, Y, Min, Max;

    internal void UpdateBounds()
    {
        var (sin, cos) = MathF.SinCos(Angle);
        X = new(cos, sin);
        Y = new(-sin, cos);
        var radius = Vector2.Abs(X) * HalfSize.X + Vector2.Abs(Y) * HalfSize.Y;
        Min = Position - radius;
        Max = Position + radius;
    }

    internal static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;
    internal static Vector2 Perp(Vector2 v) => new(-v.Y, v.X);
    internal Vector2 SpeedAt(Vector2 radius) => Velocity + AngularVelocity * Perp(radius);
    internal void Apply(Vector2 impulse, Vector2 radius)
    {
        Velocity += InvMass * impulse;
        AngularVelocity += InvInertia * Cross(radius, impulse);
    }
}
