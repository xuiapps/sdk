using System.Numerics;
using Xui.Apps.DemoApp.Pages.FaceScan;

namespace Xui.Apps.DemoApp.Pages.FaceModels;

internal sealed record RegisteredFrame(FaceFrame Frame, int Index, Matrix4x4 ToLocal, CloudFit Fit)
{
    public Vector3 Camera => Vector3.Transform(Frame.CameraMm, ToLocal);

    // Stabilize and fuse each burst independently before solving for the two
    // side poses. Apply those corrections to the original observations so the
    // final surface still has frame-level outlier rejection and view support.
    internal static HeadSurface FuseBursts(FaceModel model, CancellationToken token,
        Action<float, HeadSurface?>? progress = null)
    {
        int count = model.Frames.Length;
        bool hasLids = count == FaceModel.MaskViews * FaceModel.PerView;
        if (count != FaceModel.FrameCount && count != FaceModel.OpenViews * FaceModel.PerView && !hasLids)
            throw new InvalidDataException("Incomplete face capture.");
        int views = count / FaceModel.PerView;
        var fusion = new HeadSurface.Fusion(hasLids ? count - FaceModel.PerView : count, captureColor: true);
        PointCloudAlignment? center = null;
        for (int view = 0; view < views; view++)
        {
            token.ThrowIfCancellationRequested();
            int offset = view * FaceModel.PerView;
            var group = Align(new(model.Created, model.Frames[offset..(offset + FaceModel.PerView)]), _ => true);
            token.ThrowIfCancellationRequested();
            if (view == 0)
            {
                fusion.Append(group, token);
                // Show the first measured eye patches before fairing and denoising.
                progress?.Invoke(.5f / (views + 1), fusion.Surface(draft: true, token));
            }
            else progress?.Invoke((view + .4f) / (views + 1), null);
            var fused = view == 0 ? fusion.Surface(token: token) : HeadSurface.Build(group);
            var patch = fused.Active.Select(i => fused.Nodes[i].Point).Where(OnRigidFace).ToArray();
            if (patch.Length < 100) throw new InvalidDataException("Too little stable depth. Scan again.");
            if (center is null) center = new(patch, default);
            else
            {
                var fit = center.Align(patch, token);
                if (!fit.Accepted) throw new InvalidDataException("The scans didn’t overlap enough. Try again.");
                var correction = fit.At(1);
                if (hasLids && view == FaceModel.LidView)
                {
                    fusion.Lids = new LidPatch(fused, correction);
                    progress?.Invoke((view + 1f) / (views + 1), fusion.Surface(draft: true, token));
                    continue;
                }
                for (int i = 0; i < group.Length; i++)
                    group[i] = group[i] with { Index = offset + i, ToLocal = group[i].ToLocal * correction };
                fusion.Append(group, token);
            }
            if (progress is not null)
            {
                var preview = view == 0 ? fused : fusion.Surface(draft: true, token);
                progress((view + 1f) / (views + 1), preview);
            }
        }
        token.ThrowIfCancellationRequested();
        var surface = fusion.Surface(token: token);
        progress?.Invoke(.94f, surface);
        return surface;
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
