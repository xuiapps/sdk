// Adapted from Box2D v3.2.0 src/physics_world.c, b2CollideTask contact recycling.
// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
using System.Numerics;

namespace Xui.Physics.Box2D;

public sealed partial class Body
{
    /// <summary>Allow reusing collision geometry while relative motion is below the world's threshold.</summary>
    public bool EnableContactRecycling { get; set; } = true;
}

public sealed partial class World
{
    /// <summary>Maximum relative motion in metres for reusing a manifold. Zero always runs narrow phase.</summary>
    public float ContactRecycleDistance { get; set => field = FiniteNonnegative(value); }
    public int LastRecycledPairs { get; private set; }
    private Dictionary<(Body,Body), ManifoldCache> recycle = [], nextRecycle = [];
    private readonly record struct CachedPoint(Vector2 A, Vector2 B, Vector2 Normal, float Separation, int Feature);
    private struct ManifoldCache
    {
        internal Vector2 Relative;
        internal float AngleA, AngleB;
        internal bool Swapped;
        internal int Count;
        internal CachedPoint First, Second;
    }
    private partial struct Contact
    {
        internal CachedPoint CachePoint() => new(ra, rb, Normal, CurrentSeparation(), Feature);
    }

    private void GeneratePair(Body a, Body b)
    {
        if (ContactRecycleDistance == 0 || !a.Rigid.EnableContactRecycling || !b.Rigid.EnableContactRecycling)
        {
            PolygonContacts.Generate(a,b,this);
            return;
        }

        var relative = Vector2.Transform(b.Position-a.Position,Matrix3x2.CreateRotation(-a.Angle));
        if (!a.Rigid.FilterChanged && !b.Rigid.FilterChanged && recycle.TryGetValue((a,b),out var cached))
        {
            float da = a.Angle-cached.AngleA, db = b.Angle-cached.AngleB;
            float radius = MathF.Max(a.Rigid.Type == BodyType.Static ? 0 : a.Rigid.MaximumExtent,
                b.Rigid.Type == BodyType.Static ? 0 : b.Rigid.MaximumExtent);
            float motion = Vector2.Distance(relative,cached.Relative)+radius*MathF.Abs(MathF.Sin(db-da));
            float threshold = cached.Count > 0 ? ContactRecycleDistance : MathF.Min(ContactRecycleDistance,SpeculativeDistance);
            if (MathF.Min(MathF.Cos(da),MathF.Cos(db)) > .98f && motion < threshold)
            {
                var first = cached.Swapped ? b : a;
                var second = cached.Swapped ? a : b;
                if (cached.Count > 0) Reuse(first,second,cached.First,cached.Swapped ? db : da,cached.Swapped ? da : db);
                if (cached.Count == 2) Reuse(first,second,cached.Second,cached.Swapped ? db : da,cached.Swapped ? da : db);
                nextRecycle.Add((a,b),cached);
                LastRecycledPairs++;
                return;
            }
        }
        int start = contacts.Count;
        PolygonContacts.Generate(a,b,this);
        cached = new() { Relative = relative, AngleA = a.Angle, AngleB = b.Angle, Count = contacts.Count-start };
        if (cached.Count > 0)
        {
            cached.Swapped = contacts[start].ShapeA != a;
            cached.First = contacts[start].CachePoint();
            if (cached.Count == 2) cached.Second = contacts[start+1].CachePoint();
        }
        nextRecycle.Add((a,b),cached);
    }
    private void Reuse(Body a, Body b, CachedPoint cached, float deltaA, float deltaB)
    {
        var anchorA = Vector2.Transform(cached.A,Matrix3x2.CreateRotation(deltaA));
        var anchorB = Vector2.Transform(cached.B,Matrix3x2.CreateRotation(deltaB));
        var delta = b.Rigid.Position-a.Rigid.Position+anchorB-anchorA;
        AddAnchoredContact(a,b,cached.Normal,cached.A,cached.B,cached.Separation+Vector2.Dot(delta,cached.Normal),cached.Feature);
    }
}
