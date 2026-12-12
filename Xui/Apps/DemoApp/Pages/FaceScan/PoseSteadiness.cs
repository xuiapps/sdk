using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

/// <summary>Scores short intervals of fresh, face-local depth and retains their best score for five seconds.</summary>
internal sealed class PoseSteadiness
{
    private readonly Queue<(double Time, float Score)> intervals = new();
    private Vector3?[]? reference;
    private double? positioningStart;
    private double intervalStart;
    private float sum;
    private int comparisons;
    public float Best { get; private set; }

    public bool Observe(double time, FaceSurface face, DominoMask.Region region)
    {
        positioningStart ??= time;
        while (intervals.TryPeek(out var oldest) && time - oldest.Time > 5)
            intervals.Dequeue();

        if (reference is null)
        {
            reference = new Vector3?[face.Observations.Length];
            BeginInterval(time, face);
        }
        else
        {
            sum += Compare(face, region, reference);
            comparisons++;
            if (time - intervalStart >= 0.8)
            {
                intervals.Enqueue((time, comparisons >= 3 ? sum / comparisons : 0));
                BeginInterval(time, face);
            }
        }

        Best = 0;
        foreach (var interval in intervals) Best = Math.Max(Best, interval.Score);
        // Strong readings start immediately after a stable interval. Under noisier depth,
        // accept a usable recent interval once the user has spent five seconds positioning.
        return Best >= 0.78f || (time - positioningStart.Value >= 5 && Best >= 0.45f);
    }

    private void BeginInterval(double time, FaceSurface face)
    {
        face.Observations.CopyTo(reference!, 0);
        intervalStart = time;
        sum = 0;
        comparisons = 0;
    }

    private static float Compare(FaceSurface face, DominoMask.Region region, Vector3?[] baseline)
    {
        int marked = 0, pairedMarked = 0, paired = 0;
        float agreement = 0;
        for (int i = 0; i < baseline.Length; i++)
        {
            bool inRegion = face.Regions[i] == region;
            if (inRegion) marked++;
            if (baseline[i] is not { } before || face.Observations[i] is not { } now) continue;
            float drift = Vector3.Distance(before, now);
            if (!float.IsFinite(drift)) continue;
            paired++;
            if (inRegion) pairedMarked++;
            // Full credit within 2 mm, falling to zero at 8 mm. Each point has one vote.
            agreement += Math.Clamp((8 - drift) / 6, 0, 1);
        }
        if (marked == 0 || pairedMarked == 0 || paired < Math.Min(2, marked)) return 0;
        float coverage = Math.Min(1, pairedMarked / (0.50f * marked));
        return agreement / paired * coverage;
    }

    public void Clear()
    {
        reference = null;
        intervals.Clear();
        positioningStart = null;
        Best = 0;
    }
}
