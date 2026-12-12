using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

/// <summary>Device-local raw head coordinates in mm, capture pose and capture-time surface normals.</summary>
public static class RawScanFile
{
    private const int Version = 2;
    public static void Save(string path, IReadOnlyList<RawDepthShot> shots)
    {
        if (shots.Count is < 1 or > RawCaptureSet.Limit) throw new InvalidDataException("Invalid capture count.");
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write("XuiRawFace");
                writer.Write(Version);
                writer.Write(shots.Count);
                foreach (var shot in shots)
                {
                    Write(writer, shot.LeftEye); Write(writer, shot.RightEye); Write(writer, shot.Camera);
                    writer.Write(shot.Angle.Yaw); writer.Write(shot.Angle.Pitch);
                    writer.Write(shot.Points.Length);
                    for (int i = 0; i < shot.Points.Length; i++)
                    {
                        Write(writer, shot.Points[i]); Write(writer, shot.Normals[i]);
                    }
                    writer.Write(shot.NeighborhoodSupport);
                }
                writer.Flush();
                stream.Flush(true);
            }
            File.Move(temp, path, overwrite: true);
        }
        finally { File.Delete(temp); }
    }

    public static RawDepthShot[] Load(string path)
    {
        using var stream = File.OpenRead(path);
        using var reader = new BinaryReader(stream);
        if (reader.ReadString() != "XuiRawFace")
            throw new InvalidDataException("Unknown scan format.");
        int version = reader.ReadInt32();
        if (version is < 1 or > Version) throw new InvalidDataException("Unknown scan version.");
        int count = reader.ReadInt32();
        if (count is < 1 or > RawCaptureSet.Limit) throw new InvalidDataException("Invalid capture count.");
        var shots = new RawDepthShot[count];
        for (int i = 0; i < count; i++)
        {
            var left = Read(reader); var right = Read(reader); var camera = Read(reader);
            var angle = new CaptureAngle(reader.ReadSingle(), reader.ReadSingle());
            int n = reader.ReadInt32();
            if (n <= 0 || (long)n * (version == 1 ? 24 : 25) > stream.Length - stream.Position) throw new InvalidDataException("Incomplete point cloud.");
            var points = new Vector3[n]; var normals = new Vector3[n];
            for (int j = 0; j < n; j++) { points[j] = Read(reader); normals[j] = Read(reader); }
            var support = version == 1 ? EstimateLegacySupport(points, camera, (left + right) / 2) : reader.ReadBytes(n);
            if (support.Length != n) throw new InvalidDataException("Incomplete neighborhood weights.");
            shots[i] = new(points, normals, left, right, camera, angle, support);
        }
        return shots;
    }

    // V1 stored points in sensor row order, without intrinsics or pixel addresses.
    // Approximate that lattice on a plane facing the capture camera using the median pixel step.
    private static byte[] EstimateLegacySupport(Vector3[] points, Vector3 camera, Vector3 center)
    {
        var support = new byte[points.Length];
        if (points.Length < 42) return support;
        var forward = Vector3.Normalize(center - camera);
        var up = Math.Abs(forward.Y) < .99f ? Vector3.UnitY : Vector3.UnitX;
        var right = Vector3.Normalize(Vector3.Cross(forward, up));
        up = Vector3.Cross(right, forward);
        var uv = new Vector2[points.Length];
        var z = new float[points.Length];
        var dx = new float[points.Length - 1];
        var dy = new float[dx.Length];
        for (int i = 0; i < points.Length; i++)
        {
            var ray = points[i] - camera;
            z[i] = Vector3.Dot(ray, forward);
            if (!(z[i] > 0)) return support;
            uv[i] = new Vector2(Vector3.Dot(ray, right), Vector3.Dot(ray, up)) / z[i];
            if (i == 0) continue;
            var step = uv[i] - uv[i - 1];
            dx[i - 1] = step.X;
            dy[i - 1] = step.Y;
        }
        Array.Sort(dx);
        Array.Sort(dy);
        var horizontal = new Vector2(dx[dx.Length / 2], dy[dy.Length / 2]);
        float pitchSquared = horizontal.LengthSquared();
        if (!(pitchSquared > 1e-14f)) return support;
        horizontal /= pitchSquared;
        var vertical = new Vector2(-horizontal.Y, horizontal.X);
        var min = new Vector2(float.PositiveInfinity);
        var max = new Vector2(float.NegativeInfinity);
        for (int i = 0; i < uv.Length; i++)
        {
            uv[i] = new(MathF.Round(Vector2.Dot(uv[i], horizontal)), MathF.Round(Vector2.Dot(uv[i], vertical)));
            min = Vector2.Min(min, uv[i]);
            max = Vector2.Max(max, uv[i]);
        }
        var span = max - min + Vector2.One;
        if (!(span.X * span.Y <= 4_000_000)) return support;
        int w = (int)span.X, h = (int)span.Y;
        var grid = new float[w * h];
        for (int i = 0; i < uv.Length; i++)
        {
            uv[i] -= min;
            grid[(int)uv[i].Y * w + (int)uv[i].X] = z[i];
        }
        for (int i = 0; i < uv.Length; i++)
            support[i] = RawDepthPoints.NeighborhoodWeight(grid, w, h, (int)uv[i].X, (int)uv[i].Y);
        return support;
    }

    private static void Write(BinaryWriter writer, Vector3 v)
    {
        writer.Write(v.X); writer.Write(v.Y); writer.Write(v.Z);
    }

    private static Vector3 Read(BinaryReader reader) => new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
}
