using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

/// <summary>Local weighted plane fits in the eye frame, queried along its forward axis.</summary>
internal sealed class MaskSurface
{
    private const float Cell = 2;
    private struct Sample
    {
        public Vector3 Position, Normal;
        public float Weight;
        public int Count;
    }

    private readonly Dictionary<(int X, int Y, int Z), Sample> cells = new();
    private static int Bin(float value) => (int)MathF.Floor(value / Cell);

    public void Add(Vector3 position, Vector3 normal, float weight)
    {
        var key = (Bin(position.X), Bin(position.Y), Bin(position.Z));
        cells.TryGetValue(key, out var s);
        s.Position += position * weight;
        s.Normal += normal * weight;
        s.Weight += weight;
        s.Count++;
        cells[key] = s;
    }

    public IEnumerable<(Vector3 Point, float Weight)> Observations()
    {
        foreach (var s in cells.Values) yield return (s.Position / s.Weight, s.Weight / s.Count);
    }

    public MaskVertex Fit(Vector3 guide, bool nose)
    {
        float radius = nose ? 4 : 7;
        const float reach = 25;
        var neighbors = new List<(Vector3 Delta, Vector3 Normal, float Weight)>();
        float closest = float.PositiveInfinity, nearestXY = float.PositiveInfinity;
        Vector3 reference = default, referenceNormal = default;
        for (int x = Bin(guide.X - radius); x <= Bin(guide.X + radius); x++)
        for (int y = Bin(guide.Y - radius); y <= Bin(guide.Y + radius); y++)
        for (int z = Bin(guide.Z - reach); z <= Bin(guide.Z + reach); z++)
        {
            if (!cells.TryGetValue((x, y, z), out var s) || s.Normal.LengthSquared() < 1e-8f) continue;
            var d = s.Position / s.Weight - guide;
            float xy = d.X * d.X + d.Y * d.Y;
            if (xy >= radius * radius || Math.Abs(d.Z) > reach) continue;
            float kernel = 1 - xy / (radius * radius);
            var n = Vector3.Normalize(s.Normal);
            neighbors.Add((d, n, kernel * kernel * s.Weight / s.Count));
            float score = xy + .12f * d.Z * d.Z;
            if (score >= closest) continue;
            closest = score;
            reference = d;
            referenceNormal = n;
        }

        // Fit dz = a*dx + b*dy + c. Restrict the fit to one local surface sheet.
        float w = 0, xx = 0, xySum = 0, yy = 0, xz = 0, yz = 0;
        var sum = Vector3.Zero;
        foreach (var (d, n, weight) in neighbors)
        {
            if (Vector3.Dot(n, referenceNormal) < .55f ||
                Math.Abs(Vector3.Dot(d - reference, referenceNormal)) > (nose ? 3 : 5)) continue;
            w += weight;
            sum += weight * d;
            xx += weight * d.X * d.X;
            xySum += weight * d.X * d.Y;
            yy += weight * d.Y * d.Y;
            xz += weight * d.X * d.Z;
            yz += weight * d.Y * d.Z;
            nearestXY = Math.Min(nearestXY, d.X * d.X + d.Y * d.Y);
        }
        if (w < .6f || nearestXY > radius * radius / 4) return new(guide, false);
        var mean = sum / w;
        xx = xx / w - mean.X * mean.X;
        xySum = xySum / w - mean.X * mean.Y;
        yy = yy / w - mean.Y * mean.Y;
        xz = xz / w - mean.X * mean.Z;
        yz = yz / w - mean.Y * mean.Z;
        float determinant = xx * yy - xySum * xySum;
        if (determinant < .15f) return new(guide, false);
        float a = (yy * xz - xySum * yz) / determinant;
        float b = (xx * yz - xySum * xz) / determinant;
        float shift = mean.Z - a * mean.X - b * mean.Y;
        return Math.Abs(shift) <= reach ? new(guide with { Z = guide.Z + shift }, true) : new(guide, false);
    }
}
