using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

/// <summary>Measured sections and ridge in an eye-centered coordinate system, in millimeters.</summary>
public sealed class FaceGeometryPlan
{
    private const float Step = 2;
    public Vector3 Origin { get; }
    public Vector3 Across { get; }
    public Vector3 Up { get; }
    public Vector3 Forward { get; }
    public float EyeSpan { get; }
    public Vector3[][] LeftSection { get; private set; } = [];
    public Vector3[][] RightSection { get; private set; } = [];
    public Vector3[][] EyeLevel { get; private set; } = [];
    public Vector3[] Ridge { get; private set; } = [];
    public Vector3? Tip { get; private set; }

    private FaceGeometryPlan(Vector3 left, Vector3 right)
    {
        Origin = (left + right) / 2;
        EyeSpan = Vector3.Distance(left, right);
        if (!(EyeSpan > 0) || !float.IsFinite(EyeSpan)) return;
        Across = (right - left) / EyeSpan;
        var forward = Vector3.Cross(Across, Vector3.UnitY);
        if (forward.LengthSquared() < .001f) return;
        Forward = Vector3.Normalize(forward) * (forward.Z < 0 ? -1 : 1);
        var up = Vector3.Cross(Forward, Across);
        Up = up.Y < 0 ? -up : up;
    }

    public Vector3 ToHead(Vector3 p) => Origin + Across * p.X + Up * p.Y + Forward * p.Z;

    public static FaceGeometryPlan Build(Vector3 leftEye, Vector3 rightEye, Vector3[][] positions,
        Matrix4x4[] alignments, CancellationToken token = default)
    {
        var plan = new FaceGeometryPlan(leftEye, rightEye);
        if (plan.Up == default) return plan;
        var left = new Dictionary<int, List<float>>();
        var right = new Dictionary<int, List<float>>();
        var horizontal = new Dictionary<int, List<float>>();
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
                int ix = Bin(x), iy = Bin(y);
                if (Math.Abs(x + half) <= Step / 2) Add(left, iy, z);
                if (Math.Abs(x - half) <= Step / 2) Add(right, iy, z);
                if (Math.Abs(y) <= Step / 2) Add(horizontal, ix, z);
                if (iy <= 0 && Math.Abs(x) < half * .85f) Add(nose, (ix, iy), z);
            }
        }
        plan.LeftSection = Sections(left, (y, z) => new(-half, y, z));
        plan.RightSection = Sections(right, (y, z) => new(half, y, z));
        plan.EyeLevel = Sections(horizontal, (x, z) => new(x, 0, z));
        plan.Trace(nose);
        return plan;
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

    private void Trace(Dictionary<(int X, int Y), List<float>> bins)
    {
        var surface = new Dictionary<(int X, int Y), float>();
        foreach (var (key, samples) in bins)
            if (samples.Count >= 2) surface[key] = Median(samples);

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
                if (z > Math.Max(l, r) + 5 || path.Count > 0 && Math.Abs(z - path[^1].Z) > 8) continue;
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
            if (retreat >= 2)
            {
                if (peak >= 2 && path[peak].Z > path[0].Z + 2)
                    Tip = path[peak];
                path.RemoveRange(peak + 1, path.Count - peak - 1);
                break;
            }
        }
        Ridge = path.ToArray();
    }
}
