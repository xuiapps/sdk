using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

/// <summary>Independent face-local depth frames collected during one uninterrupted pose.</summary>
internal sealed class PoseDepthSamples
{
    private readonly List<Vector3?[]> frames = [];
    private readonly List<(Vector3 Left, Vector3 Right)> eyes = [];
    private double lastSample;
    public Vector3?[]? First => frames.Count == 0 ? null : frames[0];

    public void Add(double time, FaceSurface frame)
    {
        if (frames.Count > 0 && time - lastSample < 0.45) return;
        frames.Add((Vector3?[])frame.Observations.Clone());
        eyes.Add((frame.LeftEye, frame.RightEye));
        lastSample = time;
    }

    public void Clear()
    {
        frames.Clear();
        eyes.Clear();
    }

    public (Vector3 Left, Vector3 Right, float? IpdRange) AverageEyes()
    {
        var left = Consensus(eyes.Select(p => p.Left).ToArray(), 3);
        var right = Consensus(eyes.Select(p => p.Right).ToArray(), 3);
        if (left is null || right is null) return (eyes[^1].Left, eyes[^1].Right, null);
        var ipds = eyes.Where(p => Vector3.DistanceSquared(p.Left, left.Value) <= 9 &&
                                   Vector3.DistanceSquared(p.Right, right.Value) <= 9)
                       .Select(p => Vector3.Distance(p.Left, p.Right)).ToArray();
        return (left.Value, right.Value, ipds.Length >= 3 ? ipds.Max() - ipds.Min() : null);
    }

    public Vector3?[] Average()
    {
        var result = new Vector3?[frames[0].Length];
        Span<Vector3> samples = stackalloc Vector3[frames.Count];
        for (int i = 0; i < result.Length; i++)
        {
            int n = 0;
            foreach (var frame in frames)
                if (frame[i] is Vector3 sample) samples[n++] = sample;
            result[i] = Consensus(samples[..n], 3);
        }
        return result;
    }

    // Center on the sample with the most neighbors within 3 mm (medoid on ties).
    // Only average a strict majority, so two conflicting clusters leave a gap.
    private static Vector3? Consensus(ReadOnlySpan<Vector3> points, int minimum)
    {
        if (points.Length < minimum) return null;
        int bestCount = 0;
        float bestError = float.PositiveInfinity;
        Vector3 bestSum = default;
        foreach (var center in points)
        {
            int count = 0;
            float error = 0;
            Vector3 sum = default;
            foreach (var point in points)
            {
                float squared = Vector3.DistanceSquared(center, point);
                if (!(squared <= 9)) continue;
                count++;
                error += squared;
                sum += point;
            }
            if (count > bestCount || count == bestCount && error < bestError)
                (bestCount, bestError, bestSum) = (count, error, sum);
        }
        return bestCount >= minimum && bestCount * 2 > points.Length ? bestSum / bestCount : null;
    }

    public static FaceSurface Reconstruct(FaceSurface front, Dictionary<int, Vector3?[]> poses)
    {
        var mesh = (Vector3[])front.Mesh.Clone();
        var observed = new Vector3?[mesh.Length];
        Span<Vector3> candidates = stackalloc Vector3[3];
        for (int i = 0; i < mesh.Length; i++)
        {
            int? preferred = front.Regions[i] switch
            {
                DominoMask.Region.Front or DominoMask.Region.Nose => 0,
                DominoMask.Region.LeftTurn => -30,
                DominoMask.Region.RightTurn => 30,
                _ => null
            };
            Vector3? point = preferred is int angle ? poses[angle][i] : null;
            if (point is null)
            {
                int n = 0;
                foreach (var pose in poses.Values)
                    if (pose[i] is Vector3 sample) candidates[n++] = sample;
                point = Consensus(candidates[..n], 1);
            }
            if (point is Vector3 measured) mesh[i] = measured;
            observed[i] = point;
        }
        var triangles = new List<short>(front.Indices.Length);
        for (int i = 0; i < front.Indices.Length; i += 3)
        {
            short a = front.Indices[i], b = front.Indices[i + 1], c = front.Indices[i + 2];
            if (observed[a] is null || observed[b] is null || observed[c] is null) continue;
            triangles.Add(a); triangles.Add(b); triangles.Add(c);
        }
        return front with { Mesh = mesh, Observations = observed, Indices = triangles.ToArray(), FaceToClip = null };
    }
}
