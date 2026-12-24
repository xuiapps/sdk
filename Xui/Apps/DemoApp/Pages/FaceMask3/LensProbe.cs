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
