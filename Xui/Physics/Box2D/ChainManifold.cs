// Ported from Box2D v3.2.0 src/manifold.c, b2CollideChainSegmentAndPolygon.
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-License-Identifier: MIT
using System.Numerics;
using static System.Numerics.Vector2;

namespace Xui.Physics.Box2D;

public static partial class ConvexQuery
{
    internal static ConvexDistance ClosestFeatures(ConvexProxy a, ConvexProxy b, Span<(int A, int B)> features, out int count)
    {
        Span<Vertex> simplex = stackalloc Vertex[3];
        count = 0;
        var result = CoreDistance(a, b, default, simplex, ref count);
        for (int i = 0; i < count; i++) features[i] = (simplex[i].I, simplex[i].J);
        return result;
    }
}

public readonly partial record struct ChainSegment
{
    private enum Region { Skip, Admit, Snap }

    /// <summary>Collide a CCW convex core or capsule with the directed edge. Coordinates are in the same frame.</summary>
    public LocalManifold CollideHull(ReadOnlySpan<Vector2> vertices, Vector2 centroid, float radius)
    {
        var shape = new ConvexProxy(vertices, radius);
        if (vertices.Length < 2) throw new ArgumentException("Supply at least two vertices.", nameof(vertices));
        int count = vertices.Length;
        var p1 = Start;
        var p2 = End;
        var edge = Normalize(p2 - p1);
        var prev = Normalize(p1 - Ghost1);
        var next = Normalize(Ghost2 - p2);
        var normal = -Body.Perp(edge);
        bool convexA = Body.Cross(prev, edge) >= .01f;
        bool convexB = Body.Cross(edge, next) >= .01f;
        var n0 = convexA ? -Body.Perp(prev) : normal;
        var n2 = convexB ? -Body.Perp(next) : normal;
        bool behind = Dot(normal, centroid - p1) < 0;
        if (behind && (!convexA || Dot(n0, centroid - p1) < 0) && (!convexB || Dot(n2, centroid - p2) < 0))
            return default;

        Span<Vector2> normals = stackalloc Vector2[count];
        for (int i = 0; i < count; i++)
            normals[i] = -Body.Perp(Normalize(vertices[(i + 1) % count] - vertices[i]));
        Span<(int A, int B)> ids = stackalloc (int, int)[3];
        var distance = ConvexQuery.ClosestFeatures(new([p1, p2]), shape, ids, out int size);
        if (distance.Distance > radius + World.SpeculativeDistance) return default;
        int incident = -1, face = -1, reference = -1;
        if (!behind && distance.Distance > .0005f)
        {
            if (size == 1)
            {
                var axis = Normalize(distance.PointB - distance.PointA);
                switch (Classify(axis))
                {
                    case Region.Skip: return default;
                    case Region.Admit:
                        return new(axis, new(distance.PointA, distance.Distance - radius, (ushort)((ids[0].A << 8) | ids[0].B)), default, 1);
                }
                incident = ids[0].B;
            }
            else
            {
                int i = ids[0].B, j = ids[1].B;
                if (ids[0].A == ids[1].A)
                {
                    var towardEdge = distance.PointA - distance.PointB;
                    face = Dot(towardEdge, normals[i]) > Dot(towardEdge, normals[j]) ? i : j;
                    switch (Classify(-normals[face]))
                    {
                        case Region.Skip: return default;
                        case Region.Admit: reference = face; break;
                    }
                }
                else incident = Dot(normal, vertices[i] - p1) < Dot(normal, vertices[j] - p1) ? i : j;
            }
        }
        else
        {
            float edgeGap = Minimum(vertices, p1, normal, out incident);
            if (convexA)
            {
                float gap = Minimum(vertices, p1, n0, out _);
                if (gap > edgeGap) { incident = -1; edgeGap = gap; }
            }
            if (convexB)
            {
                float gap = Minimum(vertices, p2, n2, out _);
                if (gap > edgeGap) { incident = -1; edgeGap = gap; }
            }
            float polygonGap = float.NegativeInfinity;
            for (int i = 0; i < count; i++)
            {
                var axis = normals[i];
                if (Classify(-axis) != Region.Admit) continue;
                float gap = MathF.Min(Dot(axis, p2 - vertices[i]), Dot(axis, p1 - vertices[i]));
                if (gap > polygonGap) { polygonGap = gap; reference = i; }
            }
            if (polygonGap <= edgeGap) reference = -1;
            if (reference < 0 && incident < 0) return default;
        }

        if (reference >= 0)
        {
            int end = (reference + 1) % count;
            var axis = normals[reference];
            var origin = vertices[reference];
            var neighbor = Dot(axis, p1 - origin) < Dot(axis, p2 - origin) ? n0 : n2;
            if (Dot(neighbor, axis) < Dot(normal, axis)) return default;
            var result = Clip(origin, vertices[end], p1, p2, axis, radius, 0, (reference << 8) | 1, end << 8);
            return result.Count == 0 ? default : result with { Normal = -axis };
        }

        if (face < 0)
        {
            int prior = (incident + count - 1) % count;
            face = Dot(normal, normals[prior]) < Dot(normal, normals[incident]) ? prior : incident;
        }
        int other = (face + 1) % count;
        return Clip(p1, p2, vertices[face], vertices[other], normal, 0, radius, other, 256 | face);

        Region Classify(Vector2 axis)
        {
            if (Dot(axis, edge) <= 0)
                return !convexA ? Region.Snap : Body.Cross(axis, n0) > .01f ? Region.Skip : Region.Admit;
            return !convexB ? Region.Snap : Body.Cross(n2, axis) > .01f ? Region.Skip : Region.Admit;
        }
    }

    private static float Minimum(ReadOnlySpan<Vector2> vertices, Vector2 origin, Vector2 axis, out int index)
    {
        float minimum = float.PositiveInfinity;
        index = 0;
        for (int i = 0; i < vertices.Length; i++)
        {
            float gap = Dot(axis, vertices[i] - origin);
            if (gap < minimum) { minimum = gap; index = i; }
        }
        return minimum;
    }

    private static LocalManifold Clip(Vector2 a1, Vector2 a2, Vector2 b1, Vector2 b2, Vector2 normal,
        float radiusA, float radiusB, int id1, int id2)
    {
        var tangent = Body.Perp(normal);
        float width = Dot(a2 - a1, tangent);
        float upper = Dot(b1 - a1, tangent), lower = Dot(b2 - a1, tangent);
        if (upper < 0 || lower > width) return default;
        float span = upper - lower;
        var low = lower < 0 && span > 1.1920929e-7f ? Lerp(b2, b1, -lower / span) : b2;
        var high = upper > width && span > 1.1920929e-7f ? Lerp(b2, b1, (width - lower) / span) : b1;
        return new(normal, Point(low, id1), Point(high, id2), 2);

        ManifoldPoint Point(Vector2 position, int id)
        {
            float gap = Dot(position - a1, normal);
            return new(position + .5f * (radiusA - radiusB - gap) * normal, gap - radiusA - radiusB, (ushort)id);
        }
    }
}
