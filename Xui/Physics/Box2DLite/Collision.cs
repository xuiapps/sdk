using System.Numerics;
using static System.Numerics.Vector2;

namespace Xui.Physics.Box2DLite;

// Separating-axis face selection and incident-edge clipping from Box2D-Lite.
internal static class Collision
{
    internal static void Generate(Body a, Body b, World world)
    {
        if (!a.Vertices.IsEmpty || !b.Vertices.IsEmpty)
        {
            PolygonContacts(a, b, world);
            return;
        }
        float best = float.NegativeInfinity;
        int face = 0;
        Vector2 normal = default;
        Vector2 delta = b.Position - a.Position;
        for (int i = 0; i < 4; i++)
        {
            Vector2 axis = i switch { 0 => a.X, 1 => a.Y, 2 => b.X, _ => b.Y };
            float distance = Dot(delta, axis);
            float separation = MathF.Abs(distance) - Radius(a, axis) - Radius(b, axis);
            if (separation > 0) return;
            // Keep the earlier face when nearly tied to stabilize resting manifolds.
            if (separation > best + .0005f)
            {
                best = separation;
                face = i;
                normal = distance >= 0 ? axis : -axis;
            }
        }

        Body reference = face < 2 ? a : b;
        Body incident = face < 2 ? b : a;
        Vector2 outward = face < 2 ? normal : -normal;
        Vector2 side = face % 2 == 0 ? reference.Y : reference.X;
        Vector2 front = reference.Position + outward * Radius(reference, outward);
        float extent = Radius(reference, side);
        bool incidentX = MathF.Abs(Dot(incident.X, outward)) > MathF.Abs(Dot(incident.Y, outward));
        Vector2 axisI = incidentX ? incident.X : incident.Y;
        Vector2 along = incidentX ? incident.Y * incident.HalfSize.Y : incident.X * incident.HalfSize.X;
        int sign = Dot(axisI, outward) > 0 ? -1 : 1;
        Vector2 middle = incident.Position + axisI * (sign * (incidentX ? incident.HalfSize.X : incident.HalfSize.Y));
        Vector2 start = middle - along, end = middle + along;
        int first = 0, last = 1;
        if (!Clip(ref start, ref end, ref first, ref last, front, side, extent, 2) ||
            !Clip(ref start, ref end, ref first, ref last, front, -side, extent, 3)) return;

        int faces = ((face * 2 + (Dot(outward, face % 2 == 0 ? reference.X : reference.Y) > 0 ? 1 : 0)) * 2
            + (incidentX ? 1 : 0)) * 2 + (sign > 0 ? 1 : 0);
        Add(start, first);
        if (DistanceSquared(start, end) > 1e-12f) Add(end, last);

        void Add(Vector2 point, int clip)
        {
            float depth = -Dot(point - front, outward);
            if (depth >= 0) world.AddContact(a, b, normal, point + depth * outward, depth, faces * 4 + clip);
        }
    }

    private static float BestFace(Body reference, Body incident, out int face)
    {
        face = 0;
        float best = float.NegativeInfinity;
        for (int i = 0; i < reference.CornerCount; i++)
        {
            Vector2 n = reference.Normal(i), p = reference.Corner(i);
            float separation = float.PositiveInfinity;
            for (int j = 0; j < incident.CornerCount; j++)
                separation = MathF.Min(separation, Dot(n, incident.Corner(j) - p));
            if (separation > 0) return separation;
            if (separation > best) { best = separation; face = i; }
        }
        return best;
    }

    private static void PolygonContacts(Body a, Body b, World world)
    {
        float first = BestFace(a, b, out int faceA);
        if (first > 0) return;
        float second = BestFace(b, a, out int faceB);
        if (second > 0) return;
        bool flip = second > first + .0005f;
        Body reference = flip ? b : a, incident = flip ? a : b;
        int face = flip ? faceB : faceA;
        Vector2 normal = reference.Normal(face);
        int edge = 0;
        float smallest = float.PositiveInfinity;
        for (int i = 0; i < incident.CornerCount; i++)
        {
            float dot = Dot(normal, incident.Normal(i));
            if (dot < smallest) { smallest = dot; edge = i; }
        }
        Vector2 start = incident.Corner(edge), end = incident.Corner((edge + 1) % incident.CornerCount);
        Vector2 left = reference.Corner(face), right = reference.Corner((face + 1) % reference.CornerCount);
        Vector2 along = Body.Perp(normal);
        int featureA = 0, featureB = 1;
        if (!Clip(ref start, ref end, ref featureA, ref featureB, left, -along, 0, 2) ||
            !Clip(ref start, ref end, ref featureA, ref featureB, right, along, 0, 3)) return;
        Add(start, featureA);
        if (DistanceSquared(start, end) > 1e-12f) Add(end, featureB);

        void Add(Vector2 p, int feature)
        {
            float depth = Dot(normal, left - p);
            if (depth >= 0)
                world.AddContact(a, b, flip ? -normal : normal, p + normal * depth, depth,
                    ((flip ? 1 : 0) << 12) | (face << 7) | (edge << 2) | feature);
        }
    }

    private static float Radius(Body body, Vector2 axis) =>
        MathF.Abs(Dot(body.X, axis)) * body.HalfSize.X + MathF.Abs(Dot(body.Y, axis)) * body.HalfSize.Y;

    private static bool Clip(ref Vector2 a, ref Vector2 b, ref int featureA, ref int featureB,
        Vector2 origin, Vector2 axis, float extent, int feature)
    {
        float da = Dot(a - origin, axis) - extent, db = Dot(b - origin, axis) - extent;
        if (da > 0 && db > 0) return false;
        if (da > 0) { a = Lerp(a, b, da / (da - db)); featureA = feature; }
        else if (db > 0) { b = Lerp(b, a, db / (db - da)); featureB = feature; }
        return true;
    }
}
