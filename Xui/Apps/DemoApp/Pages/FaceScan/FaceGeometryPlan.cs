using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

/// <summary>Tracked center and estimated pupil on a 24 mm sphere, in head coordinates.</summary>
public readonly record struct EyeLandmark(Vector3 Center, Vector3 Forward)
{
    public const float RadiusMm = 12;
    public Vector3 Pupil => Center + RadiusMm * Forward;
}

/// <summary>Measured sections and ridge in an eye-centered coordinate system, in millimeters.</summary>
public sealed class FaceGeometryPlan
{
    private const float Step = 2, CenterlineHeight = 10;
    public Vector3 Origin { get; }
    public Vector3 Across { get; }
    public Vector3 Up { get; }
    public Vector3 Forward { get; }
    public float EyeSpan { get; }
    public EyeLandmark LeftEye { get; private set; }
    public EyeLandmark RightEye { get; private set; }
    public Vector3[][] LeftSection { get; private set; } = [];
    public Vector3[][] RightSection { get; private set; } = [];
    public Vector3[][] EyeLevel { get; private set; } = [];
    public Vector3[] TempleLandmarks { get; private set; } = [];
    public Vector3[] VerticalLandmarks { get; private set; } = [];
    public EllipseContours Contours { get; private set; } = new();
    public Vector3[] AddedControls { get; private set; } = [];
    public FaceQuadMesh Controls { get; private set; } = FaceQuadMesh.Empty;
    private readonly MaskSurface surface = new();

    public FaceQuadMesh Relax(float strength, CancellationToken token = default) =>
        Controls.Relax(strength, surface, token);

    public FaceQuadMesh Project(FaceQuadMesh relaxed, CancellationToken token = default) =>
        ProjectInterpolated(relaxed.Interpolate(), token);

    internal FaceQuadMesh ProjectInterpolated(FaceQuadMesh interpolated, CancellationToken token) =>
        interpolated.ProjectNormals(surface, token);
    public Vector3[] Ridge { get; private set; } = [];
    public Vector3[][] UpperRidge { get; private set; } = [];
    public Vector3? ClosestToEyes { get; private set; }
    public Vector3? Tip { get; private set; }
    public (Vector3 Upper, Vector3 Lower)? NoseAnchors { get; private set; }

    private FaceGeometryPlan(Vector3 left, Vector3 right)
    {
        Origin = (left + right) / 2;
        EyeSpan = Vector3.Distance(left, right);
        if (!(EyeSpan > 0) || !float.IsFinite(EyeSpan)) return;
        Across = (right - left) / EyeSpan;
        var forward = Vector3.Cross(Across, Vector3.UnitY);
        if (forward.LengthSquared() < .001f) return;
        Forward = Vector3.Normalize(forward) * (forward.Z < 0 ? -1 : 1);
        LeftEye = new(left, Forward);
        RightEye = new(right, Forward);
        var up = Vector3.Cross(Forward, Across);
        Up = up.Y < 0 ? -up : up;
    }

    public Vector3 ToHead(Vector3 p) => Origin + Across * p.X + Up * p.Y + Forward * p.Z;

    private void LocateEyes(RawDepthShot[] shots, Matrix4x4[] alignments)
    {
        // The cloud corrections rotate around the front capture's eye midpoint.
        Vector3 left = default, right = default;
        for (int i = 0; i < shots.Length; i++)
        {
            left += Vector3.Transform(shots[i].LeftEye - Origin, alignments[i]);
            right += Vector3.Transform(shots[i].RightEye - Origin, alignments[i]);
        }
        LeftEye = new(Origin + left / shots.Length, Forward);
        RightEye = new(Origin + right / shots.Length, Forward);
    }

    public static FaceGeometryPlan Build(Vector3 leftEye, Vector3 rightEye, Vector3[][] positions,
        Matrix4x4[] alignments, CancellationToken token = default, RawDepthShot[]? shots = null)
    {
        var plan = new FaceGeometryPlan(leftEye, rightEye);
        if (plan.Up == default) return plan;
        if (shots is { Length: > 0 }) plan.LocateEyes(shots, alignments);
        var left = new Dictionary<int, List<float>>();
        var right = new Dictionary<int, List<float>>();
        var horizontal = new Dictionary<int, List<float>>();
        var surface = plan.surface;
        var nose = new Dictionary<(int X, int Y), List<float>>();
        float half = plan.EyeSpan / 2;
        for (int c = 0; c < positions.Length; c++)
        {
            var points = positions[c];
            for (int i = 0; i < points.Length; i++)
            {
                if ((i & 1023) == 0) token.ThrowIfCancellationRequested();
                var p = Vector3.Transform(points[i] - plan.Origin, alignments[c]);
                float x = Vector3.Dot(p, plan.Across), y = Vector3.Dot(p, plan.Up), z = Vector3.Dot(p, plan.Forward);
                float weight = shots is null ? 1 : shots[c].Weights[i] / 255f;
                var normal = shots is null ? plan.Forward : Vector3.TransformNormal(shots[c].Normals[i], alignments[c]);
                surface.Add(new(x, y, z), new(Vector3.Dot(normal, plan.Across),
                    Vector3.Dot(normal, plan.Up), Vector3.Dot(normal, plan.Forward)), weight);
                int ix = Bin(x), iy = Bin(y);
                if (Math.Abs(x + half) <= Step / 2) Add(left, iy, z);
                if (Math.Abs(x - half) <= Step / 2) Add(right, iy, z);
                if (Math.Abs(y) <= Step / 2) Add(horizontal, ix, z);
                if (iy * Step <= CenterlineHeight ? Math.Abs(x) < half * .85f : Math.Abs(ix) <= 2)
                    Add(nose, (ix, iy), z);
            }
        }
        plan.LeftSection = Sections(left, (y, z) => new(-half, y, z));
        plan.RightSection = Sections(right, (y, z) => new(half, y, z));
        plan.EyeLevel = Sections(horizontal, (x, z) => new(x, 0, z));
        var leftTemple = TemplePoints(plan.EyeLevel, -half);
        var rightTemple = TemplePoints(plan.EyeLevel, half);
        if (leftTemple.Inner is null || leftTemple.Outer is null || rightTemple.Inner is null || rightTemple.Outer is null)
        {
            var templeSection = surface.TempleSection(half, token);
            leftTemple = Recover(leftTemple, -half);
            rightTemple = Recover(rightTemple, half);

            (Vector3? Inner, Vector3? Outer) Recover((Vector3? Inner, Vector3? Outer) current, float eyeX)
            {
                if (current.Inner.HasValue && current.Outer.HasValue) return current;
                var nearby = TemplePoints(templeSection, eyeX);
                return (current.Inner ?? nearby.Inner, current.Outer ?? nearby.Outer);
            }
        }
        plan.TempleLandmarks = new[] { leftTemple.Inner, leftTemple.Outer, rightTemple.Inner, rightTemple.Outer }
            .OfType<Vector3>().ToArray();
        plan.VerticalLandmarks = [.. VerticalPoints(plan.LeftSection), .. VerticalPoints(plan.RightSection)];
        plan.Trace(nose);
        var controlSurface = new ControlSurface(surface);
        plan.Contours = EllipseContours.Build(plan, surface, leftTemple, rightTemple, controlSurface, token);
        plan.Controls = MaskControls.Build(plan, leftTemple, rightTemple, surface, controlSurface, token, out var controls);
        plan.AddedControls = controls;
        return plan;
    }

    // Counterclockwise from the nose, with matching stations on the two rims.
    internal Vector3?[] RimStations(bool outer, Vector3? leftTemple, Vector3? rightTemple)
    {
        Vector3? Vertical(bool right, bool brow) => VerticalLandmarks
            .Where(p => (p.X > 0) == right && (brow
                ? (outer ? p.Y > 25 : p.Y == 25)
                : p.Y == (outer ? -40 : -20)))
            .Select(p => (Vector3?)p).FirstOrDefault();
        var rightBrow = Vertical(true, true);
        var leftBrow = Vertical(false, true);
        float browY = ((leftBrow?.Y ?? rightBrow?.Y ?? 0) + (rightBrow?.Y ?? leftBrow?.Y ?? 0)) / 2;
        Vector3? center = null;
        if (browY > 0)
            foreach (var run in UpperRidge)
                if (AtHeight(run, browY + 4) is { } p) { center = p; break; }
        return [outer ? NoseAnchors?.Lower : NoseAnchors?.Upper, Vertical(true, false),
            rightTemple, rightBrow, center, leftBrow,
            leftTemple, Vertical(false, false)];
    }

    // Use half-open cells; the tolerance keeps transformed boundary samples in their cell.
    private static int Bin(float mm) => (int)MathF.Floor(mm / Step + .50001f);

    private static void Add<TKey>(Dictionary<TKey, List<float>> bins, TKey key, float depth) where TKey : notnull
    {
        if (!bins.TryGetValue(key, out var samples)) bins.Add(key, samples = []);
        samples.Add(depth);
    }

    private static float Median(List<float> z)
    {
        z.Sort();
        return (z[(z.Count - 1) / 2] + z[z.Count / 2]) * .5f;
    }

    private static Vector3[][] Sections(Dictionary<int, List<float>> bins, Func<float, float, Vector3> point)
    {
        var runs = new List<Vector3[]>();
        var run = new List<Vector3>();
        int previous = 0;
        foreach (var (index, depths) in bins.OrderBy(b => b.Key))
        {
            if (depths.Count < 2) continue;
            float z = Median(depths);
            if (run.Count > 0 && (index != previous + 1 || Math.Abs(z - run[^1].Z) > 8))
            {
                runs.Add(run.ToArray());
                run.Clear();
            }
            run.Add(point(index * Step, z));
            previous = index;
        }
        if (run.Count > 0) runs.Add(run.ToArray());
        return runs.ToArray();
    }

    // Walk outward in each eye's horizontal section. Each target is a 3D distance
    // from its own landmark, so a receding temple can reach it with little lateral travel.
    private static (Vector3? Inner, Vector3? Outer) TemplePoints(Vector3[][] runs, float eyeX)
    {
        int direction = Math.Sign(eyeX);
        var origin = new Vector3(eyeX, 0, 0);
        float radius = 25;
        Vector3? inner = null, outer = null;
        foreach (var run in direction > 0 ? runs.AsEnumerable() : runs.Reverse())
        {
            for (int i = 1; i < run.Length; i++)
            {
                int j = direction > 0 ? i : run.Length - 1 - i;
                var a = run[j - direction];
                var b = run[j];
                if (direction * (b.X - origin.X) < 0) continue;

                // Exit intersection of this measured segment with the target sphere.
                var d = b - a;
                var offset = a - origin;
                float length2 = d.LengthSquared();
                float dot = Vector3.Dot(offset, d);
                float disc = dot * dot - length2 * (offset.LengthSquared() - radius * radius);
                if (disc < 0) continue;
                float t = (MathF.Sqrt(disc) - dot) / length2;
                if (t is < 0 or > 1) continue;
                var point = a + t * d;
                if (direction * (point.X - origin.X) < 0) continue;
                // Slide each reference back independently on its measured temple contour.
                float targetZ = point.Z - (radius == 25 ? 10 : 5);
                var start = point;
                for (int k = j; k >= 0 && k < run.Length; k += direction)
                {
                    var end = run[k];
                    if (end.Z <= targetZ)
                    {
                        var mark = Vector3.Lerp(start, end, (targetZ - start.Z) / (end.Z - start.Z));
                        if (radius == 25) inner = mark; else outer = mark;
                        break;
                    }
                    start = end;
                }
                if (radius == 30)
                {
                    if (outer.HasValue) return (inner, outer);
                    continue;
                }
                origin = point;
                radius = 30;
            }
        }
        return (inner, outer);
    }

    private static IEnumerable<Vector3> VerticalPoints(Vector3[][] runs)
    {
        foreach (var run in runs)
        {
            foreach (float height in new[] { -40f, -20f, 25f })
                if (AtHeight(run, height) is { } mark) yield return mark;

            // Move the previous upper landmark down even when coverage capped its height.
            if (run[0].Y <= 30 && run[^1].Y >= 30)
            {
                float height = Math.Min(70, run[^1].Y) - 10;
                if (height > 25 && AtHeight(run, height) is { } upper) yield return upper;
            }
        }
    }

    internal static Vector3? AtHeight(Vector3[] run, float height)
    {
        if (height < run[0].Y || height > run[^1].Y) return null;
        float index = (height - run[0].Y) / Step;
        int lower = (int)index;
        return Vector3.Lerp(run[lower], run[(int)MathF.Ceiling(index)], index - lower);
    }

    private void Trace(Dictionary<(int X, int Y), List<float>> bins)
    {
        var surface = new Dictionary<(int X, int Y), float>();
        foreach (var (key, samples) in bins)
            if (samples.Count >= 2) surface[key] = Median(samples);

        TraceRidge(surface);
        if (NoseAnchors.HasValue || bins.Count == 0) return;

        // A single observation per 2 mm cell is common around the nose. Pool
        // neighboring occupied cells only for a second attempt. An empty row
        // needs support immediately above and below, so larger gaps stay open.
        var supported = new Dictionary<(int X, int Y), float>();
        var medians = bins.ToDictionary(kv => kv.Key, kv => Median(kv.Value));
        int maxX = (int)MathF.Ceiling(EyeSpan / (2 * Step));
        int minY = medians.Keys.Min(k => k.Y), maxY = medians.Keys.Max(k => k.Y);
        var nearby = new List<float>(9);
        for (int row = minY; row <= maxY; row++)
        for (int x = -maxX; x <= maxX; x++)
        {
            nearby.Clear();
            bool same = false, before = false, after = false;
            for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                if (!medians.TryGetValue((x + dx, row + dy), out var z)) continue;
                nearby.Add(z);
                same |= dy == 0;
                before |= dy < 0;
                after |= dy > 0;
            }
            if (nearby.Count >= 3 && (same || before && after)) supported[(x, row)] = Median(nearby);
        }
        // Keep the first trace if the additional support cannot confirm a tip.
        var previous = (Ridge, UpperRidge, Tip, ClosestToEyes, NoseAnchors);
        TraceRidge(supported, allowUndercut: true);
        if (!Tip.HasValue || previous.Tip.HasValue && !NoseAnchors.HasValue)
            (Ridge, UpperRidge, Tip, ClosestToEyes, NoseAnchors) = previous;
    }

    private void TraceRidge(Dictionary<(int X, int Y), float> surface, bool allowUndercut = false)
    {
        Tip = ClosestToEyes = null;
        NoseAnchors = null;
        UpperRidge = [];
        var path = new List<Vector3>();
        int peak = 0, retreat = 0;
        for (int row = 0; ; row--)
        {
            int extent = path.Count == 0 ? (int)(EyeSpan / (4 * Step)) : 2;
            int center = path.Count == 0 ? 0 : (int)(path[^1].X / Step);
            Vector3? best = null;
            float bestScore = float.NegativeInfinity;
            for (int x = center - extent; x <= center + extent; x++)
            {
                if (!surface.TryGetValue((x, row), out float z) ||
                    !surface.TryGetValue((x - 1, row), out float l) ||
                    !surface.TryGetValue((x + 1, row), out float r)) continue;
                if (z > Math.Max(l, r) + 5) continue;
                if (path.Count > 0 && Math.Abs(z - path[^1].Z) > 8)
                {
                    // A steep measured underside may sit well behind the tip.
                    // Two supported retreating rows still have to confirm the peak.
                    if (!allowUndercut || peak < 2 || path[peak].Z <= path[0].Z + 2 || z > path[^1].Z) continue;
                }
                if (row == 0 && (!surface.TryGetValue((x - 3, 0), out float left) ||
                    !surface.TryGetValue((x + 3, 0), out float right) || z <= Math.Max(left, right) + .25f)) continue;
                float score = (l + 2 * z + r) / 4 - .035f * Math.Abs(x - center);
                if (score <= bestScore) continue;
                best = new(x * Step, row * Step, z);
                bestScore = score;
            }
            if (best is not { } p) break;
            path.Add(p);
            if (p.Z > path[peak].Z) peak = path.Count - 1;
            retreat = path[peak].Z - p.Z > 1 ? retreat + 1 : 0;
            if (retreat >= 2 && peak >= 2 && path[peak].Z > path[0].Z + 2)
            {
                Tip = path[peak];
                path.RemoveRange(peak + 1, path.Count - peak - 1);
                break;
            }
        }
        Ridge = path.ToArray();
        if (Ridge.Length == 0) return;
        ExtendUp(surface, Ridge[0]);
        var closest = FindClosest(Ridge, Ridge[0]);
        foreach (var run in UpperRidge) closest = FindClosest(run, closest);
        ClosestToEyes = closest;
        if (Tip.HasValue && closest.Y <= UpperRidge[0][^1].Y)
            NoseAnchors = SampleNoseAnchors(closest);
    }

    // Both traces meet at eye level. Measure arc length from the exact closest point
    // (possibly inside a segment) to the confirmed tip, only on the connected run.
    private (Vector3 Upper, Vector3 Lower)? SampleNoseAnchors(Vector3 top)
    {
        var path = new List<Vector3> { top };
        foreach (var point in UpperRidge[0].Reverse())
            if (point.Y > 0 && point.Y < top.Y) path.Add(point);
        foreach (var point in Ridge)
            if (point.Y < top.Y) path.Add(point);

        var lengths = new float[path.Count];
        for (int i = 1; i < path.Count; i++)
            lengths[i] = lengths[i - 1] + Vector3.Distance(path[i - 1], path[i]);
        if (lengths[^1] == 0) return null;

        Vector3 AtFraction(float fraction)
        {
            float distance = fraction * lengths[^1];
            int i = Array.FindIndex(lengths, d => d >= distance);
            return Vector3.Lerp(path[i - 1], path[i],
                (distance - lengths[i - 1]) / (lengths[i] - lengths[i - 1]));
        }
        return (AtFraction(.1f), AtFraction(.6f));
    }

    private void ExtendUp(Dictionary<(int X, int Y), float> surface, Vector3 bridge)
    {
        var runs = new List<Vector3[]>();
        var run = new List<Vector3> { bridge };
        foreach (int row in surface.Keys.Select(k => k.Y).Where(y => y > 0).Distinct().Order())
        {
            float y = row * Step;
            float t = Math.Min(1, y / CenterlineHeight);
            float x = bridge.X * (1 - t * t * (3 - 2 * t));
            float column = x / Step;
            int left = (int)MathF.Floor(column), right = (int)MathF.Ceiling(column);
            if (!surface.TryGetValue((left, row), out float a) || !surface.TryGetValue((right, row), out float b) ||
                Math.Abs(a - b) > 8) continue;
            float z = float.Lerp(a, b, column - left);
            if (run.Count > 0 && (y != run[^1].Y + Step || Math.Abs(run[^1].Z - z) > 8))
            {
                runs.Add(run.ToArray());
                run.Clear();
            }
            run.Add(new(x, y, z));
        }
        if (run.Count > 0) runs.Add(run.ToArray());
        UpperRidge = runs.ToArray();
    }

    // The local origin is the eye midpoint. The minimum can lie inside a drawn segment.
    private static Vector3 FindClosest(Vector3[] run, Vector3 closest)
    {
        for (int i = 0; i < run.Length; i++)
        {
            var p = run[i];
            if (i > 0)
            {
                var a = run[i - 1];
                var d = p - a;
                float lengthSquared = d.LengthSquared();
                if (lengthSquared > 0)
                    p = a + d * Math.Clamp(-Vector3.Dot(a, d) / lengthSquared, 0, 1);
            }
            if (p.LengthSquared() < closest.LengthSquared()) closest = p;
        }
        return closest;
    }
}
