// Circle ownership tests ported from Box2D v3.2.0 src/manifold.c.
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-License-Identifier: MIT
using System.Numerics;

namespace Xui.Physics.Box2D;

/// <summary>A directed edge with adjacent ghost vertices. The solid side is on the right.</summary>
public readonly partial record struct ChainSegment(Vector2 Ghost1, Vector2 Start, Vector2 End, Vector2 Ghost2)
{
    public LocalManifold Collide(Circle circle)
    {
        var edge = End - Start;
        var center = circle.Center;
        if (Body.Cross(edge, center - Start) > 0) return default;
        float u = Vector2.Dot(edge, End - center), v = Vector2.Dot(edge, center - Start);
        Vector2 closest;
        if (v <= 0)
        {
            if (Vector2.Dot(Start - Ghost1, center - Start) <= 0) return default;
            closest = Start;
        }
        else if (u <= 0)
        {
            if (Vector2.Dot(Ghost2 - End, center - End) > 0) return default;
            closest = End;
        }
        else closest = (u * Start + v * End) / edge.LengthSquared();

        var normal = PhysicsMath.Normalize(center - closest, out float distance);
        float separation = distance - circle.Radius;
        if (separation > World.SpeculativeDistance) return default;
        return new(normal, new(.5f * (closest + center - circle.Radius * normal), separation, 0), default, 1);
    }
}

public sealed partial class Body
{
    private readonly Vector2 ghost1, ghost2;
    public bool IsChainSegment { get; }
    internal bool SupportsHullTerrain { get; }
    internal Body(ChainSegment segment, bool supportsHulls) : this(segment.Start, segment.End, 0, 0, chain: true)
    {
        IsChainSegment = true;
        SupportsHullTerrain = supportsHulls;
        ghost1 = segment.Ghost1 - Position;
        ghost2 = segment.Ghost2 - Position;
    }

    internal ChainSegment Terrain => new(Position + ghost1.X * X + ghost1.Y * Y,
        Corner(0), Corner(1), Position + ghost2.X * X + ghost2.Y * Y);
}

public sealed partial class World
{
    /// <summary>Create static one-sided terrain for circular visitors. The first and last
    /// vertices are ghosts. Each interior edge gets a removable body.</summary>
    public Body[] AddCircleTerrain(ReadOnlySpan<Vector2> vertices) => BuildTerrain(vertices, false);

    /// <summary>Create one-sided chain terrain for circles, capsules and convex polygons.</summary>
    public Body[] AddTerrain(ReadOnlySpan<Vector2> vertices) => BuildTerrain(vertices, true);

    /// <summary>Create one static body owning all edges. For open chains the end vertices are ghosts.
    /// A loop uses every input vertex once. Edges expose their solid side on the right.</summary>
    public Body AddChain(Vector2 origin, ReadOnlySpan<Vector2> vertices, bool loop = false)
    {
        ValidateChain(vertices);
        if (loop && Vector2.DistanceSquared(vertices[^1],vertices[0]) <= .005f * .005f)
            throw new ArgumentException("Supply distinct first and last vertices for a loop.",nameof(vertices));
        var parent = AddCompound(origin,BodyType.Static);
        int n = vertices.Length;
        int count = loop ? n : n-3;
        for (int i = 0; i < count; i++)
        {
            int start = loop ? i : i+1;
            var segment = new ChainSegment(vertices[(start+n-1)%n],vertices[start],
                vertices[(start+1)%n],vertices[(start+2)%n]);
            var edge = new Body(segment,true);
            edge.Parent = parent;
            edge.FixtureCenter = edge.Position;
            edge.FixtureId = new(worldId,checked(++nextShapeSerial));
            edge.UpdateBounds();
            edge.MeasureExtent();
            parent.Fixtures!.Add(edge);
            fixtureIds.Add(edge.FixtureId,edge);
            SyncFixture(edge);
            AddProxy(edge);
        }
        RecomputeCompoundMass(parent);
        return parent;
    }

    /// <summary>Return the total fixture count and copy the IDs that fit, in attachment order.</summary>
    public int GetShapes(Body body, Span<ShapeId> destination)
    {
        if (body?.Owner != this) throw new ArgumentException("Supply a registered body.",nameof(body));
        if (body.Fixtures == null)
        {
            if (!destination.IsEmpty) destination[0] = body.PrimaryShape;
            return 1;
        }
        for (int i = 0; i < Math.Min(destination.Length,body.Fixtures.Count); i++)
            destination[i] = body.Fixtures[i].FixtureId;
        return body.Fixtures.Count;
    }

    private Body[] BuildTerrain(ReadOnlySpan<Vector2> vertices, bool supportsHulls)
    {
        ValidateChain(vertices);
        var edges = new Body[vertices.Length - 3];
        for (int i = 0; i < edges.Length; i++)
            edges[i] = Register(new Body(new ChainSegment(vertices[i], vertices[i+1], vertices[i+2], vertices[i+3]), supportsHulls), false);
        return edges;
    }
    private static void ValidateChain(ReadOnlySpan<Vector2> vertices)
    {
        if (vertices.Length < 4) throw new ArgumentException("Supply at least four chain vertices.", nameof(vertices));
        for (int i = 0; i < vertices.Length; i++)
        {
            if (!float.IsFinite(vertices[i].LengthSquared()) ||
                (i > 0 && Vector2.DistanceSquared(vertices[i], vertices[i-1]) <= .005f * .005f))
                throw new ArgumentException("Chain vertices must be finite and separated by more than linear slop.", nameof(vertices));
        }
    }
}
