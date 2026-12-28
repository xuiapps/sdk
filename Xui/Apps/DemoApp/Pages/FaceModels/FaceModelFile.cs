using System.Numerics;
using System.Runtime.InteropServices;

namespace Xui.Apps.DemoApp.Pages.FaceModels;

/// <summary>Portable v1 .xuiface files. See README.md for the layout and units.</summary>
public static class FaceModelFile
{
    private static ReadOnlySpan<byte> Magic => "XUIFACE\0"u8;
    public const int Version = 1;
    private const int MaxPixels = 1024 * 1024;
    private const int SampleBytes = 20;

    public static string Save(string directory, FaceModel model)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"Face-{model.Created.UtcDateTime:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.xuiface");
        var temp = path + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new BinaryWriter(stream))
            {
                Require(model.Frames.Length == FaceModel.FrameCount);
                writer.Write(Magic);
                writer.Write(Version);
                writer.Write(model.Created.ToUnixTimeMilliseconds());
                writer.Write(FaceModel.Views);
                writer.Write(FaceModel.PerView);
                double previous = 0;
                foreach (var frame in model.Frames)
                {
                    Validate(frame, previous);
                    previous = frame.DepthTimestamp;
                    writer.Write(frame.Timestamp);
                    writer.Write(frame.DepthTimestamp);
                    Write(writer, frame.CameraToWorld);
                    Write(writer, frame.HeadToWorld);
                    Write(writer, frame.LeftEye);
                    Write(writer, frame.RightEye);
                    writer.Write(frame.Width);
                    writer.Write(frame.Height);
                    writer.Write(frame.Samples.Length);
                    writer.Write(MemoryMarshal.AsBytes(frame.Samples.AsSpan()));
                }
                writer.Flush();
                stream.Flush(true);
            }
            File.Move(temp, path);
            return path;
        }
        finally { File.Delete(temp); }
    }

    public static FaceModel Load(string path)
    {
        using var stream = File.OpenRead(path);
        using var reader = new BinaryReader(stream);
        Require(reader.ReadBytes(Magic.Length).AsSpan().SequenceEqual(Magic));
        int version = reader.ReadInt32();
        if (version != Version) throw new InvalidDataException($"Unsupported face model version {version}.");
        long created = reader.ReadInt64();
        Require(created is >= 0 and <= 253402300799999);
        Require(reader.ReadInt32() == FaceModel.Views && reader.ReadInt32() == FaceModel.PerView);
        var frames = new FaceFrame[FaceModel.FrameCount];
        for (int i = 0; i < frames.Length; i++)
        {
            double timestamp = reader.ReadDouble(), depthTime = reader.ReadDouble();
            var camera = Read<Matrix4x4>(reader);
            var head = Read<Matrix4x4>(reader);
            var left = Read<Vector3>(reader);
            var right = Read<Vector3>(reader);
            int w = reader.ReadInt32(), h = reader.ReadInt32(), count = reader.ReadInt32();
            Require(count is > 0 and <= MaxPixels && (long)count * SampleBytes <= stream.Length - stream.Position);
            var samples = new FaceSample[count];
            stream.ReadExactly(MemoryMarshal.AsBytes(samples.AsSpan()));
            frames[i] = new(timestamp, depthTime, camera, head, left, right, w, h, samples);
            Validate(frames[i], i == 0 ? 0 : frames[i - 1].DepthTimestamp);
        }
        Require(stream.Position == stream.Length);
        return new(DateTimeOffset.FromUnixTimeMilliseconds(created), frames);
    }

    private static void Require(bool valid)
    {
        if (!valid) throw new InvalidDataException("Invalid or incomplete face model.");
    }

    private static void Validate(FaceFrame frame, double previous)
    {
        Require(BitConverter.IsLittleEndian && System.Runtime.CompilerServices.Unsafe.SizeOf<FaceSample>() == SampleBytes);
        Require(double.IsFinite(frame.Timestamp) && double.IsFinite(frame.DepthTimestamp) && frame.DepthTimestamp > previous);
        Require(float.IsFinite(frame.LeftEye.LengthSquared()) && float.IsFinite(frame.RightEye.LengthSquared()));
        Require(ValidTransform(frame.CameraToWorld) && ValidTransform(frame.HeadToWorld));
        long area = (long)frame.Width * frame.Height;
        Require(frame.Width > 0 && frame.Height > 0 && area <= MaxPixels && frame.Samples.Length > 0);
        int last = -1;
        foreach (ref readonly var sample in frame.Samples.AsSpan())
        {
            Require(sample.Pixel > last && sample.Pixel < area && float.IsFinite(sample.Position.LengthSquared()));
            last = sample.Pixel;
        }
    }

    private static bool ValidTransform(Matrix4x4 value)
    {
        foreach (float f in MemoryMarshal.Cast<Matrix4x4, float>(new ReadOnlySpan<Matrix4x4>(in value)))
            if (!float.IsFinite(f)) return false;
        return Matrix4x4.Invert(value, out _);
    }

    private static void Write<T>(BinaryWriter writer, T value) where T : unmanaged =>
        writer.Write(MemoryMarshal.AsBytes(new ReadOnlySpan<T>(in value)));

    private static T Read<T>(BinaryReader reader) where T : unmanaged
    {
        T value = default;
        reader.BaseStream.ReadExactly(MemoryMarshal.AsBytes(new Span<T>(ref value)));
        return value;
    }
}
