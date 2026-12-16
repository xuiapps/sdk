// Zero-radius polygon face selection and clipping adapted from Box2D v3.2.0 src/manifold.c.
// SPDX-FileCopyrightText: 2023 Erin Catto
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
        float sa = BestFace(a, b, out int faceA);
        if (sa > World.SpeculativeDistance) return;
        float sb = BestFace(b, a, out int faceB);
        if (sb > World.SpeculativeDistance) return;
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
        if (upper < 0 || lower > width) return;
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
            if (separation <= World.SpeculativeDistance)
                world.AddContact(a, b, flip ? -normal : normal, p - .5f * separation * normal,
                    separation, (vertexA << 8) | vertexB);
        }
    }
}
