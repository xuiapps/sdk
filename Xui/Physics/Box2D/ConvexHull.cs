// Ported from Box2D v3.2.0 src/hull.c.
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-License-Identifier: MIT
using System.Numerics;

namespace Xui.Physics.Box2D;

public static class ConvexHull
{
    public const int MaxPoints = 8;
    private const float Slop = .005f;

    /// <summary>Write a counterclockwise hull, returning zero for degenerate input.
    /// The output span must have room for the input point count.</summary>
    public static int Compute(ReadOnlySpan<Vector2> points, Span<Vector2> hull)
    {
        if (points.Length is < 3 or > MaxPoints) return 0;
        if (hull.Length < points.Length) throw new ArgumentException("Insufficient hull storage.", nameof(hull));
        Span<Vector2> unique = stackalloc Vector2[MaxPoints];
        int count = 0;
        var min = points[0]; var max = min;
        foreach (var point in points)
        {
            if (!float.IsFinite(point.LengthSquared())) return 0;
            min = Vector2.Min(min, point); max = Vector2.Max(max, point);
            bool duplicate = false;
            foreach (var existing in unique[..count])
                if (Vector2.DistanceSquared(point, existing) < .25f * Slop * Slop) { duplicate = true; break; }
            if (!duplicate) unique[count++] = point;
        }
        if (count < 3) return 0;
        var first = TakeExtreme(unique, ref count, .5f * (min + max));
        var last = TakeExtreme(unique, ref count, first);
        var edge = PhysicsMath.Normalize(last - first, out _);
        Span<Vector2> left = stackalloc Vector2[MaxPoints];
        Span<Vector2> right = stackalloc Vector2[MaxPoints];
        int nl = 0, nr = 0;
        foreach (var p in unique[..count])
        {
            float side = Body.Cross(p - first, edge);
            if (side >= 2 * Slop) right[nr++] = p;
            else if (side <= -2 * Slop) left[nl++] = p;
        }
        int size = 0;
        hull[size++] = first;
        Append(first, last, right[..nr], hull, ref size);
        hull[size++] = last;
        Append(last, first, left[..nl], hull, ref size);

        for (int i = 0; i < size && size > 2;)
        {
            int middle = (i + 1) % size;
            var chord = PhysicsMath.Normalize(hull[(i + 2) % size] - hull[i], out _);
            if (Body.Cross(hull[middle] - hull[i], chord) > 2 * Slop) { i++; continue; }
            hull[(middle + 1)..size].CopyTo(hull[middle..]);
            size--;
            i = 0;
        }
        return size < 3 ? 0 : size;
    }

    private static Vector2 TakeExtreme(Span<Vector2> points, ref int count, Vector2 center)
    {
        int best = 0;
        float max = Vector2.DistanceSquared(points[0], center);
        for (int i = 1; i < count; i++)
        {
            float d = Vector2.DistanceSquared(points[i], center);
            if (d > max) { best = i; max = d; }
        }
        var result = points[best];
        points[best] = points[--count];
        return result;
    }

    private static void Append(Vector2 a, Vector2 b, ReadOnlySpan<Vector2> points, Span<Vector2> hull, ref int size)
    {
        Span<Vector2> right = stackalloc Vector2[MaxPoints];
        var edge = PhysicsMath.Normalize(b - a, out _);
        int count = 0;
        float max = 0;
        Vector2 best = default;
        foreach (var p in points)
        {
            float d = Body.Cross(p - a, edge);
            if (d > 0) right[count++] = p;
            if (d > max) { max = d; best = p; }
        }
        if (max < 2 * Slop) return;
        Append(a, best, right[..count], hull, ref size);
        hull[size++] = best;
        Append(best, b, right[..count], hull, ref size);
    }

    public static bool IsValid(ReadOnlySpan<Vector2> hull)
    {
        if (hull.Length is < 3 or > MaxPoints) return false;
        for (int i = 0; i < hull.Length; i++)
        {
            var a = hull[i];
            int next = (i + 1) % hull.Length;
            var edge = PhysicsMath.Normalize(hull[next] - a, out _);
            for (int j = 0; j < hull.Length; j++)
                if (j != i && j != next && !(Body.Cross(hull[j] - a, edge) < 0)) return false;
            var chord = PhysicsMath.Normalize(hull[(i + 2) % hull.Length] - a, out _);
            if (!(Body.Cross(hull[next] - a, chord) > Slop)) return false;
        }
        return true;
    }
}

public sealed partial class World
{
    /// <summary>Build a convex shape from up to eight unordered points relative to origin.</summary>
    public Body AddHull(Vector2 origin, ReadOnlySpan<Vector2> points, float mass, bool isSensor = false)
    {
        Span<Vector2> hull = stackalloc Vector2[ConvexHull.MaxPoints];
        int count = ConvexHull.Compute(points, hull);
        if (count == 0) throw new ArgumentException("The points do not span a convex area.", nameof(points));
        return AddPolygon(origin, hull[..count], mass, isSensor);
    }
}
