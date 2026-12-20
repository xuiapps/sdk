using System.Numerics;
using Xui.Apps.DemoApp.Pages.FaceScan;

namespace Xui.Apps.DemoApp.Pages.FaceModels;

internal sealed record RegisteredFrame(FaceFrame Frame, int Index, Matrix4x4 ToLocal, CloudFit Fit)
{
    public Vector3 Camera => Vector3.Transform(Frame.CameraMm, ToLocal);

    // Stabilize and fuse each burst independently before solving for the two
    // side poses. Apply those corrections to the original observations so the
    // final surface still has frame-level outlier rejection and view support.
    internal static HeadSurface FuseBursts(FaceModel model, CancellationToken token)
    {
        var frames = new RegisteredFrame[FaceModel.FrameCount];
        PointCloudAlignment? center = null;
        for (int view = 0; view < FaceModel.Views; view++)
        {
            token.ThrowIfCancellationRequested();
            int offset = view * FaceModel.PerView;
            var group = Align(new(model.Created, model.Frames[offset..(offset + FaceModel.PerView)]), _ => true);
            var fused = HeadSurface.Build(group);
            var patch = fused.Active.Select(i => fused.Nodes[i].Point).Where(OnRigidFace).ToArray();
            if (patch.Length < 100) throw new InvalidDataException("Too little stable depth. Scan again.");
            Matrix4x4 correction = Matrix4x4.Identity;
            if (center is null) center = new(patch, default);
            else
            {
                var fit = center.Align(patch, token);
                if (!fit.Accepted) throw new InvalidDataException("The scans didn’t overlap enough. Try again.");
                correction = fit.At(1);
            }
            foreach (var f in group)
                frames[offset + f.Index] = f with { Index = offset + f.Index, ToLocal = f.ToLocal * correction };
        }
        token.ThrowIfCancellationRequested();
        return HeadSurface.Build(frames, captureColor: true);
    }

    private static bool OnRigidFace(Vector3 p) => Math.Abs(p.X) < 62 && p.Y is > -46 and < 51 &&
        p.Z is > -21 and < 68 && (Math.Abs(Math.Abs(p.X) - 33) > 14 || Math.Abs(p.Y) > 9);

    // Keep the front eye frame fixed. Side ARKit head poses can disagree by several
    // millimeters. Register on the shared, relatively rigid upper face only.
    public static RegisteredFrame[] Align(FaceModel model, Func<int, bool> include)
    {
        int[] ids = Enumerable.Range(0, model.Frames.Length).Where(include).ToArray();
        int anchor = ids.First(i => i < FaceModel.PerView);
        var front = model.Frames[anchor];
        var origin = (front.LeftEye + front.RightEye) * .5f;
        var x = Vector3.Normalize(front.LeftEye - front.RightEye);
        var z = Vector3.Normalize(Vector3.Cross(x, Vector3.UnitY));
        if (z.Z < 0)
            z = -z;
        var local = Matrix4x4.CreateTranslation(-origin) *
            Matrix4x4.Transpose(Matrix4x4.CreateWorld(default, -z, Vector3.Cross(z, x)));
        Vector3[] Patch(FaceFrame frame)
        {
            var points = new List<Vector3>();
            foreach (ref readonly var sample in frame.Samples.AsSpan())
            {
                var p = Vector3.Transform(sample.Position, local);
                if (OnRigidFace(p))
                    points.Add(p);
            }
            return points.ToArray();
        }
        // Match the reference lookup grid with robust cell centers. Taking
        // the most anterior of dozens of returns biases every fit forward.
        Vector3[] Reduced(FaceFrame source) => Patch(source).GroupBy(p => ((int)MathF.Floor(p.X / 3), (int)MathF.Floor(p.Y / 3)))
            .Where(cell => cell.Count() >= 4)
            .Select(cell =>
            {
                var depth = cell.OrderBy(p => p.Z).ToArray();
                int trim = depth.Length / 4;
                var center = Vector3.Zero;
                for (int j = trim; j < depth.Length - trim; j++) center += depth[j];
                return center / (depth.Length - 2 * trim);
            }).ToArray();
        var solver = new PointCloudAlignment(Reduced(front), default);
        var result = new RegisteredFrame[ids.Length];
        Parallel.For(0, ids.Length, i =>
        {
            int id = ids[i];
            var frame = model.Frames[id];
            var fit = id == anchor ? new CloudFit(Quaternion.Identity, default, 1, 0, true)
                : solver.Align(Reduced(frame));
            result[i] = new(frame, id, local * fit.At(1), fit);
        });
        return result;
    }
}
