using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

/// <summary>Device-local raw head coordinates in mm, capture pose and capture-time surface normals.</summary>
public static class RawScanFile
{
    private const int Version = 1;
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
        if (reader.ReadString() != "XuiRawFace" || reader.ReadInt32() != Version)
            throw new InvalidDataException("Unknown scan format.");
        int count = reader.ReadInt32();
        if (count is < 1 or > RawCaptureSet.Limit) throw new InvalidDataException("Invalid capture count.");
        var shots = new RawDepthShot[count];
        for (int i = 0; i < count; i++)
        {
            var left = Read(reader); var right = Read(reader); var camera = Read(reader);
            var angle = new CaptureAngle(reader.ReadSingle(), reader.ReadSingle());
            int n = reader.ReadInt32();
            if (n <= 0 || (long)n * 24 > stream.Length - stream.Position) throw new InvalidDataException("Incomplete point cloud.");
            var points = new Vector3[n]; var normals = new Vector3[n];
            for (int j = 0; j < n; j++) { points[j] = Read(reader); normals[j] = Read(reader); }
            shots[i] = new(points, normals, left, right, camera, angle);
        }
        return shots;
    }

    private static void Write(BinaryWriter writer, Vector3 v)
    {
        writer.Write(v.X); writer.Write(v.Y); writer.Write(v.Z);
    }

    private static Vector3 Read(BinaryReader reader) => new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
}
