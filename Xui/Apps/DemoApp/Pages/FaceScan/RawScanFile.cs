using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

/// <summary>Device-local raw head coordinates in mm, capture pose and capture-time surface normals.</summary>
public static class RawScanFile
{
    private const int Version = 3, MaxStoredCaptures = 12;
    public static void Save(string path, IReadOnlyList<RawDepthShot> shots)
    {
        if (shots.Count is < 1 or > MaxStoredCaptures) throw new InvalidDataException("Invalid capture count.");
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
                    writer.Write(shot.Grid is not null);
                    if (shot.Grid is { } grid)
                    {
                        writer.Write(grid.Width); writer.Write(grid.Height); Write(writer, grid.Forward);
                        writer.Write(grid.Estimated);
                        foreach (int pixel in grid.Pixels) writer.Write(pixel);
                    }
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
        if (count is < 1 or > MaxStoredCaptures) throw new InvalidDataException("Invalid capture count.");
        var shots = new RawDepthShot[count];
        for (int i = 0; i < count; i++)
        {
            var left = Read(reader); var right = Read(reader); var camera = Read(reader);
            var angle = new CaptureAngle(reader.ReadSingle(), reader.ReadSingle());
            int n = reader.ReadInt32();
            if (n <= 0 || (long)n * (version == 1 ? 24 : 25) > stream.Length - stream.Position) throw new InvalidDataException("Incomplete point cloud.");
            var points = new Vector3[n]; var normals = new Vector3[n];
            for (int j = 0; j < n; j++) { points[j] = Read(reader); normals[j] = Read(reader); }
            var grid = version < 3 ? EstimateLegacyGrid(points, camera, (left + right) / 2) : null;
            var support = version == 1 ? EstimateLegacySupport(points, camera, grid) : reader.ReadBytes(n);
            if (support.Length != n) throw new InvalidDataException("Incomplete neighborhood weights.");
            if (version == 3 && reader.ReadBoolean())
            {
                int width = reader.ReadInt32(), height = reader.ReadInt32();
                var forward = Read(reader);
                bool estimated = reader.ReadBoolean();
                long area = (long)width * height;
                if (width <= 0 || height <= 0 || area > 4_000_000 || !(Math.Abs(forward.LengthSquared() - 1) < .001f)
                    || (long)n * sizeof(int) > stream.Length - stream.Position) throw new InvalidDataException("Invalid depth grid.");
                var pixels = new int[n];
                for (int j = 0; j < pixels.Length; j++)
                {
                    pixels[j] = reader.ReadInt32();
                    if ((uint)pixels[j] >= area) throw new InvalidDataException("Invalid depth pixel.");
                }
                grid = new(width, height, pixels, forward, estimated);
            }
            shots[i] = new(points, normals, left, right, camera, angle, support, grid);
        }
        return shots;
    }

    // V1 and V2 stored points in sensor row order, without intrinsics or pixel addresses.
    // Approximate that lattice on a plane facing the capture camera using the median pixel step.
    private static DepthPixelGrid? EstimateLegacyGrid(Vector3[] points, Vector3 camera, Vector3 center)
    {
        if (points.Length < 3) return null;
        var forward = Vector3.Normalize(center - camera);
        var up = Math.Abs(forward.Y) < .99f ? Vector3.UnitY : Vector3.UnitX;
        var right = Vector3.Normalize(Vector3.Cross(forward, up));
        up = Vector3.Cross(right, forward);
        var uv = new Vector2[points.Length];
        var dx = new float[points.Length - 1];
        var dy = new float[dx.Length];
        for (int i = 0; i < points.Length; i++)
        {
            var ray = points[i] - camera;
            float z = Vector3.Dot(ray, forward);
            if (!(z > 0)) return null;
            uv[i] = new Vector2(Vector3.Dot(ray, right), Vector3.Dot(ray, up)) / z;
            if (i == 0) continue;
            var step = uv[i] - uv[i - 1];
            dx[i - 1] = step.X;
            dy[i - 1] = step.Y;
        }
        Array.Sort(dx);
        Array.Sort(dy);
        var horizontal = new Vector2(dx[dx.Length / 2], dy[dy.Length / 2]);
        float pitchSquared = horizontal.LengthSquared();
        if (!(pitchSquared > 1e-14f)) return null;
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
        if (!(span.X * span.Y <= 4_000_000)) return null;
        int w = (int)span.X, h = (int)span.Y;
        var pixels = new int[points.Length];
        for (int i = 0; i < uv.Length; i++)
        {
            uv[i] -= min;
            pixels[i] = (int)uv[i].Y * w + (int)uv[i].X;
        }
        return new(w, h, pixels, forward, Estimated: true);
    }

    private static byte[] EstimateLegacySupport(Vector3[] points, Vector3 camera, DepthPixelGrid? grid)
    {
        var support = new byte[points.Length];
        if (grid is null) return support;
        var depths = new float[grid.Width * grid.Height];
        for (int i = 0; i < points.Length; i++)
            depths[grid.Pixels[i]] = Vector3.Dot(points[i] - camera, grid.Forward);
        for (int i = 0; i < points.Length; i++)
            support[i] = RawDepthPoints.NeighborhoodWeight(depths, grid.Width, grid.Height,
                grid.Pixels[i] % grid.Width, grid.Pixels[i] / grid.Width);
        return support;
    }

    private static void Write(BinaryWriter writer, Vector3 v)
    {
        writer.Write(v.X); writer.Write(v.Y); writer.Write(v.Z);
    }

    private static Vector3 Read(BinaryReader reader) => new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
}
