using System.Numerics;
using Xui.Apps.DemoApp.Pages.FaceModels;
using Xui.Apps.DemoApp.Pages.FaceScan;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>A ball pulled toward the nose dip rolling on the face-facing lens surface.</summary>
internal sealed record LensProbe(Vector3[] Path, Vector3[] Contacts)
{
    internal const float Radius = 4;
    private const float Step = .75f, EyeExclusion = 16, ContactTolerance = .03f;
    private readonly record struct Constraint(Vector3 Point, Vector3 Normal, float Gap);

    internal readonly record struct Hit(Vector3 Skin, Vector3 Projected);
    internal sealed record Fan(Hit[] Hits, int First, int Used, float Slope, Vector2 Anchor, Vector3 A, Vector3 B)
    {
        internal Vector2 Join { get; init; } = Anchor + Vector2.UnitY;
    }

    // Shoot straight from the optical center. Unlike the rolling seed these
    // balls stop on first contact, so they cannot all slide to the same spot.
    internal static Fan? Sweep(SurfaceProfile face, LensPlane plane, Vector3 origin, Vector3 outward,
        float halfIpd, Vector3 seed, CancellationToken token)
    {
        float angle = MathF.Atan2(Vector3.Dot(seed - origin, outward), Vector3.Dot(seed - origin, plane.Up));
        if (angle >= 0) return null;
        var hits = new List<Hit>();
        var start = origin - Radius * plane.Normal;
        const float spacing = MathF.Tau / (2 * MaskLenses.Rays);
        for (; angle <= MathF.PI / 2; angle += spacing)
        {
            token.ThrowIfCancellationRequested();
            var (x, y) = MathF.SinCos(angle);
            var ray = x * outward + y * plane.Up;
            float cap = MaskLenses.Envelope(halfIpd, x, y);
            var skin = FirstContact(face, start, ray, cap, Radius, out _);
            if (skin is not { } p) break;
            hits.Add(new(p, plane.ToHead(plane.Project(p))));
        }
        if (hits.Count == 0) return null;
        var fan = Fit(hits.ToArray(), origin, outward, plane.Up);
        return RefineJoin(fan, face, plane, origin, outward, halfIpd, token);
    }

    // The rolling balls find the brow tangent. Locate the join independently
    // with three adjacent spokes centered on the proposed join. First
    // check the 1 mm clearance directly in the lens plane. If it misses,
    // try progressively larger balls tangent to the back of that plane.
    internal static Fan RefineJoin(Fan fan, SurfaceProfile face, LensPlane plane, Vector3 origin,
        Vector3 outward, float halfIpd, CancellationToken token)
    {
        if (fan.Used < 4 || fan.Join is not { X: < 0, Y: > 0 and < MaskLenses.HalfHeight }) return fan;
        float angle = MathF.Atan2(fan.Join.X, fan.Join.Y);
        const float spacing = MathF.Tau / MaskLenses.Steps;
        foreach (float setback in (ReadOnlySpan<float>)[0, 1, 1.5f, 2, 2.5f, 3, 3.5f])
        {
            token.ThrowIfCancellationRequested();
            float radius = setback == 0 ? MaskLenses.Clearance : setback;
            Vector2? Stop(float direction)
            {
                var (x, y) = MathF.SinCos(direction);
                float cap = MaskLenses.Envelope(halfIpd, x, y);
                if (FirstContact(face, origin - setback * plane.Normal, x * outward + y * plane.Up, cap, radius, out float r) is null)
                    return null;
                return new Vector2(x, y) * r;
            }

            // Require a coherent local patch. One grazing hit or a remote
            // feature beyond the brow must not displace the whole arch.
            if (Stop(angle) is not { } center || Vector2.Distance(center, fan.Join) > Radius) continue;
            if (center.LengthSquared() <= fan.Join.LengthSquared()) break;
            if (Stop(angle - spacing) is { } before && Stop(angle + spacing) is { } after &&
                Vector2.Distance(before, center) <= 2 && Vector2.Distance(after, center) <= 2 &&
                center.Y < MaskLenses.HalfHeight)
                return fan with { Join = center };
        }
        return fan;
    }

    internal static Fan Fit(Hit[] hits, Vector3 origin, Vector3 outward, Vector3 up)
    {
        Vector2 Local(int i)
        {
            var p = hits[i].Projected - origin;
            return new(Vector3.Dot(p, outward), Vector3.Dot(p, up));
        }

        // Early shots can still climb the nose wall. The innermost
        // contact is the turn from the nose toward the temple.
        int first = 0;
        for (int i = 1; i < hits.Length; i++)
            if (Local(i).X < Local(first).X) first = i;
        // Drop grazing hits at the outer end, keeping the near-bridge direction.
        int n = hits.Length - first;
        int count = Math.Min(8, n - (n >= 7 ? 2 : n >= 5 ? 1 : 0));
        Vector2 mean = default;
        for (int i = first; i < first + count; i++) mean += Local(i);
        mean /= count;
        float xx = 0, xy = 0;
        for (int i = first; i < first + count; i++)
        {
            var d = Local(i) - mean;
            xx += d.X * d.X;
            xy += d.X * d.Y;
        }
        // A short or nearly vertical set of contacts gives no reliable brow tangent.
        if (count < 3 || xx < count || Local(first + count - 1).X - Local(first).X < 3)
            return new(hits, first, 0, 0, default, default, default);
        float slope = xy / xx;
        Vector2 Line(float x) => new(x, mean.Y + slope * (x - mean.X));
        Vector3 World(Vector2 p) => origin + p.X * outward + p.Y * up;
        var anchor = Line(Local(first).X);
        return new(hits, first, count, slope, anchor, World(anchor), World(Line(Local(first + count - 1).X)));
    }

    private static Vector3? FirstContact(SurfaceProfile face, Vector3 start, Vector3 ray, float cap,
        float radius, out float r)
    {
        // Distance to the surface cannot decrease faster than travel along the ray.
        const float stride = 4;
        r = 0;
        while (true)
        {
            var center = start + r * ray;
            float step = stride;
            if (face.Closest(center, radius + stride, EyeExclusion) is { } hit)
            {
                step = Vector3.Distance(center, hit) - radius;
                if (step <= ContactTolerance) return r == 0 ? null : hit;
            }
            if (r >= cap) return null;
            r = Math.Min(cap, r + step);
        }
    }

    internal static LensProbe? Roll(HeadSurface mesh, LensPlane plane, Vector3 start, Vector3? dip,
        CancellationToken token)
    {
        if (dip is not { } target || Math.Abs(Vector3.Dot(target - plane.Origin, plane.Normal)) >= 6)
            return null;
        token.ThrowIfCancellationRequested();
        // Tangency puts the center one radius behind the face-facing lens plane.
        var offsetToCenter = Radius * plane.Normal;
        plane = plane with { Origin = plane.Origin - offsetToCenter };
        start -= offsetToCenter;
        target = plane.ToHead(plane.Project(target));
        // Only triangles inside the swept slab can touch the ball.
        float Height(int i) => Vector3.Dot(mesh.Nodes[i].Point - plane.Origin, plane.Normal);
        var candidates = new List<HeadSurface.Triangle>();
        foreach (var face in mesh.Faces)
        {
            float a = Height(face.A), b = Height(face.B), c = Height(face.C);
            if (Math.Min(a, Math.Min(b, c)) <= Radius + ContactTolerance &&
                Math.Max(a, Math.Max(b, c)) >= -Radius - ContactTolerance)
                candidates.Add(face);
        }

        var path = new List<Vector3> { start };
        var nearby = new List<Constraint>();
        const float reach = Radius + Step;
        for (int step = 0; step < 160; step++)
        {
            token.ThrowIfCancellationRequested();
            var center = path[^1];
            nearby.Clear();
            foreach (var face in candidates)
            {
                var a = mesh.Nodes[face.A].Point;
                var b = mesh.Nodes[face.B].Point;
                var c = mesh.Nodes[face.C].Point;
                var min = Vector3.Min(a, Vector3.Min(b, c));
                var max = Vector3.Max(a, Vector3.Max(b, c));
                if (Vector3.DistanceSquared(center, Vector3.Clamp(center, min, max)) > reach * reach) continue;
                var point = SurfaceProfile.ClosestOnTriangle(center, a, b, c);
                var offset = center - point;
                float gap = offset.Length();
                if (gap > reach || mesh.EyeDistance(point) <= EyeExclusion) continue;
                if (gap < 1e-5f) return null;
                var normal = offset / gap;
                normal -= plane.Normal * Vector3.Dot(normal, plane.Normal);
                nearby.Add(new(point, normal, gap - Radius));
            }

            // Project the pull onto the allowed side of each triangle's
            // supporting plane. This keeps the entire step clear, while
            // letting the ball slide tangentially after its first contact.
            var pull = target - center;
            var move = pull * (Step / Math.Max(Step, pull.Length()));
            for (int pass = 0; pass < 24; pass++)
            {
                bool changed = false;
                foreach (var constraint in nearby)
                {
                    var n = constraint.Normal;
                    float overlap = -constraint.Gap - Vector3.Dot(move, n);
                    if (overlap <= .00001f) continue;
                    if (n.LengthSquared() < 1e-9f) return null;
                    move += n * (overlap / n.LengthSquared());
                    changed = true;
                }
                if (!changed) break;
            }

            if (move.LengthSquared() < .001f * .001f)
            {
                var contacts = new List<Vector3>();
                foreach (var hit in nearby.OrderBy(c => c.Gap))
                {
                    if (hit.Gap < -.001f) return null;
                    if (hit.Gap > ContactTolerance) break;
                    // Adjacent triangles often describe the same contact.
                    if (contacts.All(p => Vector3.DistanceSquared(hit.Point, p) > 1))
                        contacts.Add(hit.Point);
                }
                return new(path.ToArray(), contacts.ToArray());
            }
            if (move.LengthSquared() > Step * Step) move = Vector3.Normalize(move) * Step;
            path.Add(plane.ToHead(plane.Project(center + move)));
        }
        // Never present a stalled or still-moving probe as settled.
        return null;
    }
}
