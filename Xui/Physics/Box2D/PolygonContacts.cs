// Polygon face selection and clipping adapted from Box2D v3.2.0 src/manifold.c.
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-FileCopyrightText: 2026 Erin Catto (contact.c)
// SPDX-License-Identifier: MIT
using System.Numerics;
using static System.Numerics.Vector2;

namespace Xui.Physics.Box2D;

internal static class PolygonContacts
{
    private static float BestFace(Body reference, Body incident, out int face)
    {
        float best = float.NegativeInfinity;
        face = 0;
        for (int i = 0; i < reference.CornerCount; i++)
        {
            Vector2 origin = reference.Corner(i), normal = reference.Normal(i);
            float separation = float.PositiveInfinity;
            for (int j = 0; j < incident.CornerCount; j++)
                separation = MathF.Min(separation, Dot(normal, incident.Corner(j) - origin));
            if (separation > best) { best = separation; face = i; }
        }
        return best;
    }

    internal static void Generate(Body a, Body b, World world)
    {
        if (a.IsChainSegment || b.IsChainSegment)
        {
            if (!a.IsChainSegment) (a, b) = (b, a);
            if (b.IsChainSegment || (b.CornerCount != 1 && !a.SupportsHullTerrain)) return;
            LocalManifold m;
            if (b.CornerCount == 1) m = a.Terrain.Collide(new(b.Position, b.Radius));
            else
            {
                Span<Vector2> vertices = stackalloc Vector2[b.CornerCount];
                for (int i = 0; i < vertices.Length; i++) vertices[i] = b.Corner(i);
                m = a.Terrain.CollideHull(vertices, b.Position, b.Radius);
            }
            if (m.Count == 2)
            {
                world.AddContact(a, b, m.Normal, m.First.Point, m.First.Separation, m.First.Id);
                world.AddContact(a, b, m.Normal, m.Second.Point, m.Second.Separation, m.Second.Id);
                return;
            }
            if (m.Count != 0) world.AddContact(a, b, m.Normal, m.First.Point, m.First.Separation, m.First.Id);
            return;
        }
        if (a.CornerCount == 1 || b.CornerCount == 1)
        {
            var other = b.CornerCount == 1 ? a : b;
            var ball = b.CornerCount == 1 ? b : a;
            CircleContact(other, ball, world);
            return;
        }
        // Native registers polygon/capsule with the polygon as shape A.
        if (a.CornerCount == 2 && b.CornerCount > 2) (a, b) = (b, a);
        float radius = a.Radius + b.Radius;
        float sa = BestFace(a, b, out int faceA);
        if (sa > radius + World.SpeculativeDistance) return;
        float sb = BestFace(b, a, out int faceB);
        if (sb > radius + World.SpeculativeDistance) return;
        bool flip = sb > sa;
        var reference = flip ? b : a;
        var incident = flip ? a : b;
        int face = flip ? faceB : faceA;
        int faceEnd = (face + 1) % reference.CornerCount;
        Vector2 normal = reference.Normal(face);
        float minDot = float.PositiveInfinity;
        int edge = 0;
        for (int i = 0; i < incident.CornerCount; i++)
        {
            float dot = Dot(normal, incident.Normal(i));
            if (dot < minDot) { minDot = dot; edge = i; }
        }
        int edgeEnd = (edge + 1) % incident.CornerCount;
        Vector2 origin = reference.Corner(face), tangent = Body.Perp(normal);
        Vector2 high = incident.Corner(edge), low = incident.Corner(edgeEnd);
        float width = Dot(reference.Corner(faceEnd) - origin, tangent);
        float upper = Dot(high - origin, tangent), lower = Dot(low - origin, tangent);
        if (upper < 0 || lower > width)
        {
            // Native tests separated vertices once a face gap exceeds one tenth of linear slop.
            if (radius > 0 || MathF.Max(sa, sb) > .0005f) ClosestCorners(a, b, world);
            return;
        }
        float span = upper - lower;
        Vector2 clippedLow = lower < 0 && span > 1.1920929e-7f ? Lerp(low, high, -lower / span) : low;
        Vector2 clippedHigh = upper > width && span > 1.1920929e-7f ? Lerp(low, high, (width - lower) / span) : high;
        if (flip)
        {
            Add(clippedHigh, edge, faceEnd);
            Add(clippedLow, edgeEnd, face);
        }
        else
        {
            Add(clippedLow, face, edgeEnd);
            Add(clippedHigh, faceEnd, edge);
        }

        void Add(Vector2 p, int vertexA, int vertexB)
        {
            float separation = Dot(p - origin, normal);
            if (separation - radius <= World.SpeculativeDistance)
                world.AddContact(a, b, flip ? -normal : normal, p + .5f * (reference.Radius - incident.Radius - separation) * normal,
                    separation - radius, (vertexA << 8) | vertexB);
        }
    }

    private static void CircleContact(Body other, Body ball, World world)
    {
        var circle = new Circle(ball.Position, ball.Radius);
        LocalManifold manifold;
        int feature = 0;
        if (other.CornerCount == 1)
            manifold = Contacts.Collide(new Circle(other.Position, other.Radius), circle, Transform.Identity);
        else if (other.CornerCount == 2)
            manifold = Contacts.Collide(new Capsule(other.Corner(0), other.Corner(1), other.Radius), circle, Transform.Identity);
        else
        {
            float separation = float.NegativeInfinity;
            for (int i = 0; i < other.CornerCount; i++)
            {
                float distance = Dot(ball.Position - other.Corner(i), other.Normal(i));
                if (distance > separation) { separation = distance; feature = i; }
            }
            if (separation > other.Radius + ball.Radius + World.SpeculativeDistance) return;
            Vector2 start = other.Corner(feature), end = other.Corner((feature + 1) % other.CornerCount);
            Vector2 edge = end - start;
            if (separation > 1.1920929e-7f && (Dot(ball.Position - start, edge) < 0 || Dot(ball.Position - end, edge) > 0))
            {
                Vector2 corner = Dot(ball.Position - start, edge) < 0 ? start : end;
                manifold = Contacts.Collide(new Circle(corner, other.Radius), circle, Transform.Identity);
            }
            else
            {
                Vector2 normal = other.Normal(feature);
                Vector2 point = ball.Position - .5f * (ball.Radius + separation - other.Radius) * normal;
                world.AddContact(other, ball, normal, point, separation - ball.Radius - other.Radius, 0);
                return;
            }
        }
        if (manifold.Count > 0)
            world.AddContact(other, ball, manifold.Normal, manifold.First.Point, manifold.First.Separation, manifold.First.Id);
    }

    // Vertex contacts can be speculative even on polygons with zero skin radius.
    private static void ClosestCorners(Body a, Body b, World world)
    {
        float minimum = float.PositiveInfinity;
        int ia = 0, ib = 0;
        for (int i = 0; i < a.CornerCount; i++)
            for (int j = 0; j < b.CornerCount; j++)
            {
                float squared = DistanceSquared(a.Corner(i), b.Corner(j));
                if (squared < minimum) { minimum = squared; ia = i; ib = j; }
            }
        var hit = Contacts.Collide(new Circle(a.Corner(ia), a.Radius), new Circle(b.Corner(ib), b.Radius), Transform.Identity);
        if (hit.Count > 0)
            world.AddContact(a, b, hit.Normal, hit.First.Point, hit.First.Separation, (ia << 8) | ib);
    }
}
