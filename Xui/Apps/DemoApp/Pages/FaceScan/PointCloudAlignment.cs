using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

/// <summary>A rigid correction in millimeters about the front capture's eye midpoint.</summary>
public readonly record struct CloudFit(Quaternion Rotation, Vector3 Translation, float Overlap, float ErrorMm, bool Accepted)
{
    public Matrix4x4 At(float fraction)
    {
        if (!Accepted || fraction <= 0) return Matrix4x4.Identity;
        fraction = Math.Min(1, fraction);
        return Matrix4x4.CreateFromQuaternion(Quaternion.Slerp(Quaternion.Identity, Rotation, fraction))
            * Matrix4x4.CreateTranslation(Translation * fraction);
    }
}

/// <summary>Local point-to-plane ICP against the visible surface of the fixed frontal capture.</summary>
public sealed class PointCloudAlignment
{
    // Bin the frontal surface in the head's XY plane. The nearest frontal surface
    // in each bin (+Z) supplies the target, never a hidden layer behind it.
    private const float Cell = 3;
    private readonly Dictionary<(int X, int Y), (Vector3 Point, Vector3 Normal)> target = [];
    private readonly Vector3 center;
    private readonly Matrix4x4 viewToHead, headToView;
    private static int Bin(float x) => (int)MathF.Floor(x / Cell);

    public static CloudFit[] AlignCaptures(IReadOnlyList<RawDepthShot> shots, int reference, CancellationToken token = default)
    {
        var anchor = shots[reference];
        var solver = new PointCloudAlignment(anchor.Points, anchor.Center, anchor.ToCamera);
        var fits = new CloudFit[shots.Count];
        for (int i = 0; i < shots.Count; i++)
            if (i != reference) fits[i] = solver.Align(shots[i].Points, token);
        return fits;
    }

    public PointCloudAlignment(Vector3[] front, Vector3 center, Vector3? toCamera = null)
    {
        this.center = center;
        // Index visible surfaces in the chosen reference camera's plane, including oblique references.
        var axis = toCamera ?? Vector3.UnitZ;
        var up = Math.Abs(axis.Y) < .99f ? Vector3.UnitY : Vector3.UnitX;
        viewToHead = Matrix4x4.CreateWorld(Vector3.Zero, -axis, up);
        headToView = Matrix4x4.Transpose(viewToHead);
        var grid = new Dictionary<(int, int), Vector3>();
        foreach (var sample in front)
        {
            var p = Vector3.Transform(sample - center, headToView);
            var key = (Bin(p.X), Bin(p.Y));
            if (!grid.TryGetValue(key, out var existing) || p.Z > existing.Z) grid[key] = p;
        }
        foreach (var ((x, y), p) in grid)
        {
            if (!grid.TryGetValue((x - 1, y), out var l) || !grid.TryGetValue((x + 1, y), out var r) ||
                !grid.TryGetValue((x, y - 1), out var b) || !grid.TryGetValue((x, y + 1), out var t)) continue;
            if (Math.Max(Math.Max(Math.Abs(l.Z - p.Z), Math.Abs(r.Z - p.Z)),
                Math.Max(Math.Abs(t.Z - p.Z), Math.Abs(b.Z - p.Z))) > 9) continue;
            var normal = Vector3.Cross(r - l, t - b);
            if (normal.LengthSquared() > 0.01f) target[(x, y)] = (p, Vector3.Normalize(normal));
        }
    }

    public CloudFit Align(Vector3[] side, CancellationToken token = default)
    {
        var voxels = new HashSet<(int, int, int)>();
        var samples = new List<Vector3>();
        foreach (var sample in side)
        {
            var p = Vector3.Transform(sample - center, headToView);
            if (voxels.Add((Bin(p.X), Bin(p.Y), Bin(p.Z)))) samples.Add(p);
        }
        Matrix4x4 pose = Matrix4x4.Identity;
        const float captureRadius = 60; // Scale angular columns into the same units as translation.
        var system = new double[6, 7];
        Span<float> row = stackalloc float[6];
        for (int iteration = 0; ; iteration++)
        {
            token.ThrowIfCancellationRequested();
            Array.Clear(system);
            int pairs = 0;
            double squared = 0;
            float radius = iteration < 6 ? 9 : 5;
            foreach (var sample in samples)
            {
                var point = Vector3.Transform(sample, pose);
                if (!Nearest(point, radius, out var q, out var n)) continue;
                float residual = Vector3.Dot(n, point - q);
                float weight = 1 / Math.Max(1, Math.Abs(residual) / 1.5f); // Huber loss in mm.
                var angular = Vector3.Cross(point, n) / captureRadius;
                row[0] = angular.X; row[1] = angular.Y; row[2] = angular.Z;
                row[3] = n.X; row[4] = n.Y; row[5] = n.Z;
                for (int i = 0; i < 6; i++)
                {
                    for (int j = 0; j < 6; j++) system[i, j] += weight * row[i] * row[j];
                    system[i, 6] -= weight * row[i] * residual;
                }
                pairs++;
                squared += residual * residual;
            }
            float overlap = (float)pairs / Math.Max(1, samples.Count);
            float rms = pairs == 0 ? float.PositiveInfinity : (float)Math.Sqrt(squared / pairs);
            if (pairs < 40 || overlap < .2f || !Solve(system, pairs * 1e-5))
                return new(Quaternion.Identity, default, overlap, rms, false);
            var angle = new Vector3((float)system[0, 6], (float)system[1, 6], (float)system[2, 6]) / captureRadius;
            var shift = new Vector3((float)system[3, 6], (float)system[4, 6], (float)system[5, 6]);
            float radians = angle.Length();
            var rotation = Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(pose));
            if (iteration >= 6 && (iteration == 20 || radians < .0003f && shift.Length() < .03f))
            {
                bool reliable = rms <= 3 && radians < .005f && shift.Length() < .35f &&
                    pose.Translation.Length() <= 15 && Math.Abs(rotation.W) >= MathF.Cos(MathF.PI / 24);
                var headPose = headToView * pose * viewToHead;
                return new(Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(headPose)), headPose.Translation, overlap, rms, reliable);
            }
            if (radians > 0)
                pose *= Matrix4x4.CreateFromAxisAngle(angle / radians, radians);
            pose *= Matrix4x4.CreateTranslation(shift);
        }
    }

    private bool Nearest(Vector3 p, float radius, out Vector3 match, out Vector3 normal)
    {
        match = normal = default;
        float best = radius * radius;
        bool found = false;
        for (int x = Bin(p.X - radius); x <= Bin(p.X + radius); x++)
        for (int y = Bin(p.Y - radius); y <= Bin(p.Y + radius); y++)
        {
            if (!target.TryGetValue((x, y), out var candidate)) continue;
            float distance = Vector3.DistanceSquared(p, candidate.Point);
            if (distance >= best) continue;
            (match, normal) = candidate;
            best = distance;
            found = true;
        }
        return found;
    }

    // Pivoted elimination rejects rank-deficient fits (e.g. a single flat patch).
    private static bool Solve(double[,] a, double tolerance)
    {
        for (int i = 0; i < 6; i++)
        {
            int pivot = i;
            for (int j = i + 1; j < 6; j++)
                if (Math.Abs(a[j, i]) > Math.Abs(a[pivot, i])) pivot = j;
            if (Math.Abs(a[pivot, i]) < tolerance) return false;
            for (int k = i; k <= 6; k++) (a[i, k], a[pivot, k]) = (a[pivot, k], a[i, k]);
            double divisor = a[i, i];
            for (int k = i; k <= 6; k++) a[i, k] /= divisor;
            for (int j = 0; j < 6; j++)
            {
                if (j == i) continue;
                double factor = a[j, i];
                for (int k = i; k <= 6; k++) a[j, k] -= factor * a[i, k];
            }
        }
        return true;
    }
}
