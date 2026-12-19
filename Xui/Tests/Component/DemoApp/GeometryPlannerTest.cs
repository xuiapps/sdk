using System.Numerics;
using Microsoft.Extensions.DependencyInjection;
using Xui.Apps.DemoApp.Pages.FaceScan;
using Xui.Core.Abstract;
using Xui.Core.Abstract.Events;
using Xui.Core.Actual;
using Xui.Core.Math2D;
using Xui.Core.Canvas;
using Xui.Core.UI;
using Xui.Runtime.Software;
using Xui.Runtime.Software.Actual;
using Xui.Runtime.Test.Actual;

namespace Xui.Tests.DemoApp.Example;

public class GeometryPlannerTest
{
    private sealed class PlannerClock : TimeProvider
    {
        private long ticks;
        public override long GetTimestamp() => ticks;
        public void FinishPress() => ticks += TimestampFrequency;
    }

    private static readonly Vector3 Left = new(-32, 0, 0), Right = new(32, 0, 0);

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-10, 10)]
    [InlineData(0, 15)]
    [InlineData(30, 20)]
    public void SharedLensPlaneFollowsPupilsAndDefaultsToSixCentimeterCircles(float down, float distance)
    {
        var face = FaceGeometryPlan.Build(Left, Right, [[]], [Matrix4x4.Identity]);
        var lens = new LensPlan(face, [], [], down, distance);
        var gaze = Vector3.Transform(Vector3.UnitZ, Matrix4x4.CreateRotationX(down * MathF.PI / 180));
        Assert.True(lens.HasOutline(lens.Left));
        Assert.False(lens.Symmetric);
        Assert.True(Vector3.Distance(Left + 12 * gaze, lens.Left.Pupil) < .001f);
        Assert.Equal(Left, lens.Left.SightOrigin);
        Assert.Equal(Right, lens.Right.SightOrigin);
        Assert.True(Vector3.Distance(lens.Left.Pupil + distance * gaze, lens.Plane.ToHead(lens.Left.Center)) < .001f);
        Assert.Equal(48, LensPlan.RayCount);
        for (int i = 0; i < LensPlan.RayCount; i++)
        {
            var p = lens.Outline(lens.Left, i);
            Assert.Equal(1, Vector2.Dot(Vector2.Normalize(p),
                new(MathF.Sin(i * MathF.PI / 24), MathF.Cos(i * MathF.PI / 24))), 4);
            Assert.Equal(lens.Outline(lens.Left, (i + 1) % 48), lens.Outline(lens.Left, i, 1));
            for (int j = 0; j < 8; j++)
            {
                var sample = lens.Outline(lens.Left, i, j / 8f);
                var a = lens.Plane.ToHead(lens.Left.ToPlane(sample));
                var b = lens.Plane.ToHead(lens.Right.ToPlane(lens.Outline(lens.Right, i, j / 8f)));
                Assert.Equal(30, sample.Length(), 3);
                Assert.Equal(30, lens.Outline(lens.Left, i, j / 8f, smoothed: true).Length(), 3);
                Assert.Equal(distance, Vector3.Dot(a - lens.Left.Pupil, gaze), 3);
                Assert.True(Vector3.Distance(b, a * new Vector3(-1, 1, 1)) < .001f);
            }
        }
    }

    [Theory]
    [InlineData(-10, -5)]
    [InlineData(5, 5)]
    [InlineData(-2.5f, 1.5f)]
    public void EyeAdjustmentUsesHeadAxesAndRecastsFromBothCenters(float forward, float up)
    {
        var face = FaceGeometryPlan.Build(Left, Right, [[]], [Matrix4x4.Identity]);
        var shift = new Vector3(0, up, forward);
        var gaze = new Vector3(0, -.5f, MathF.Sqrt(.75f));
        var blocker = Left + shift + gaze * 10;
        var plan = new LensPlan(face, [[blocker]], [Matrix4x4.Identity], 30, 15, eyeOffset: new(forward, up));
        Assert.Equal(Left + shift, plan.Left.SightOrigin);
        Assert.Equal(Right + shift, plan.Right.SightOrigin);
        Assert.True(plan.Left.Blocked);
        Assert.False(plan.Right.Blocked);
        Assert.True(Vector3.Distance(shift + 27 * gaze, plan.Plane.Origin) < .001f);
        foreach (var eye in new[] { plan.Left, plan.Right })
        {
            Assert.True(Vector3.Distance(eye.SightOrigin + gaze * 12, eye.Pupil) < .001f);
            Assert.True(Vector3.Distance(eye.Pupil + gaze * 15, plan.Plane.ToHead(eye.Center)) < .001f);
        }
        Assert.Equal(Left, face.LeftEye.Center);
        Assert.Equal(Right, face.RightEye.Center);
    }

    [Fact]
    public void DiameterChangesKeepTheWholeRimOnItsOwnSideOfTheMidline()
    {
        var face = FaceGeometryPlan.Build(Left, Right, [[]], [Matrix4x4.Identity]);
        var lens = new LensPlan(face, [], [], 25, 15);
        foreach (bool symmetric in new[] { false, true })
        {
            lens.SetPreview(0, symmetric);
            Assert.False(lens.HasOutline(lens.Left));
            Assert.False(lens.HasOutline(lens.Right));
            lens.SetPreview(100, symmetric);
            foreach (var eye in new[] { lens.Left, lens.Right })
            {
                Assert.Equal(32, lens.Outline(eye, 12).X, 3);
                Assert.Equal(50, lens.Outline(eye, 0).Y, 3);
                Assert.Equal(-50, lens.Outline(eye, 36).X, 3);
                for (int i = 0; i < LensPlan.RayCount; i++)
                for (int j = 0; j < 32; j++)
                {
                    var p = lens.Outline(eye, i, j / 32f);
                    Assert.True(eye.ToPlane(p).X * eye.InwardSign <= .0001f);
                    var shape = lens.Outline(eye, i, j / 32f, smoothed: true);
                    Assert.True(eye.ToPlane(shape).X * eye.InwardSign <= .0001f);
                    Assert.True(shape.Length() <= 50.0001f);
                    if (p.X < 31.999f) Assert.Equal(50, p.Length(), 3);
                }
            }
        }
    }

    [Fact]
    public void UnequalEyeDepthsProjectToOnePlaneAndClipAtSevenAndAHalfDegrees()
    {
        RawDepthShot shot = new([], [], Left + 3 * Vector3.UnitZ, Right - 3 * Vector3.UnitZ, default, default);
        var face = FaceGeometryPlan.Build(Left, Right, [[]], [Matrix4x4.Identity], shots: [shot]);
        var (x, y) = MathF.SinCos(MathF.PI / 24);
        var obstacle = Right + new Vector3(-20 * x, 20 * y, 27);
        var lens = new LensPlan(face, [[obstacle]], [Matrix4x4.Identity], 0, 15);
        Assert.Equal(18, lens.Outline(lens.Right, 1).Length(), 3);
        Assert.Equal(30, lens.Outline(lens.Left, 1).Length(), 3);
        Assert.Equal(30, lens.Outline(lens.Right, 0).Length(), 3);
        Assert.Equal(12, Vector3.Distance(lens.Left.Pupil, lens.Plane.ToHead(lens.Left.Center)), 3);
        Assert.Equal(18, Vector3.Distance(lens.Right.Pupil, lens.Plane.ToHead(lens.Right.Center)), 3);
        foreach (var eye in new[] { lens.Left, lens.Right })
        for (int i = 0; i < LensPlan.RayCount; i++)
            Assert.Equal(27, lens.Plane.ToHead(eye.ToPlane(lens.Outline(eye, i))).Z, 3);

        var tilted = new LensPlan(face, [], [], 30, 15);
        var normal = new Vector3(0, -.5f, MathF.Sqrt(.75f));
        foreach (var eye in new[] { tilted.Left, tilted.Right })
        {
            var ray = tilted.Plane.ToHead(eye.Center) - eye.Pupil;
            Assert.True(Vector3.Distance(Vector3.Normalize(ray), normal) < .001f);
            for (int i = 0; i < LensPlan.RayCount; i++)
                Assert.Equal(27, Vector3.Dot(tilted.Plane.ToHead(eye.ToPlane(tilted.Outline(eye, i))), normal), 3);
        }
    }

    [Fact]
    public void LensRaysUseNearestAlignedSampleOnEitherSide()
    {
        var face = FaceGeometryPlan.Build(Left, Right, [[]], [Matrix4x4.Identity]);
        // The second scan places a point 20 mm inward on the left. The right
        // has a farther hit and a sample beyond the lens.
        var lens = new LensPlan(face, [[new(7, 0, 27), new(22, 0, 30)], [new(-16, 0, 27)]],
            [Matrix4x4.Identity, Matrix4x4.CreateTranslation(4, 0, 0)], 0, 15);
        Assert.Equal(18, lens.Outline(lens.Left, 12).X, 3);
        Assert.Equal(23, lens.Outline(lens.Right, 12).X, 3);
        lens.SetPreview(60, true);
        Assert.Equal(-14, lens.Plane.ToHead(lens.Left.ToPlane(lens.Outline(lens.Left, 12))).X, 3);
        Assert.Equal(14, lens.Plane.ToHead(lens.Right.ToPlane(lens.Outline(lens.Right, 12))).X, 3);
        lens.SetPreview(60, false);
        Assert.Equal(23, lens.Outline(lens.Right, 12).X, 3);
        var blocked = new LensPlan(face, [[new(32, 0, 27)]], [Matrix4x4.Identity], 0, 15);
        Assert.False(blocked.HasOutline(blocked.Right));
        Assert.True(blocked.HasOutline(blocked.Left));
        blocked.SetPreview(60, true);
        Assert.False(blocked.HasOutline(blocked.Left));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(25)]
    public void BrowBetweenEyeAndLensClipsBothOutlinesAtFirstSightlineContact(float down)
    {
        var face = FaceGeometryPlan.Build(Left, Right, [[]], [Matrix4x4.Identity]);
        var turn = Matrix4x4.CreateRotationX(down * MathF.PI / 180);
        var brow = Left + Vector3.Transform(new Vector3(0, 10, 18), turn);
        var lens = new LensPlan(face, [[brow]], [Matrix4x4.Identity], down, 15);
        Assert.Equal(30, lens.Outline(lens.Right, 0).Y, 3);
        lens.SetPreview(60, true);
        float top = lens.Outline(lens.Left, 0).Y;
        Assert.InRange(top, 11, 12);
        Assert.Equal(top, lens.Outline(lens.Right, 0).Y);
        Assert.Equal(-30, lens.Outline(lens.Left, 24).Y, 3);
        foreach (var eye in new[] { lens.Left, lens.Right })
        {
            var sample = brow + (eye == lens.Left ? Vector3.Zero : Right - Left);
            float Clearance(float y)
            {
                var ray = lens.Plane.ToHead(eye.ToPlane(new(0, y))) - eye.SightOrigin;
                float t = Vector3.Dot(sample - eye.SightOrigin, ray) / ray.LengthSquared();
                Assert.InRange(t, 0, 1);
                return Vector3.Distance(sample, eye.SightOrigin + ray * t);
            }
            Assert.Equal(2, Clearance(top), 3);
            Assert.True(Clearance(top - .1f) > 2);
            Assert.True(Clearance(top + .1f) < 2);
            Assert.True(Clearance(30) > 2); // Testing just the final ray would miss the brow.
        }
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1.25, .84375)]
    [InlineData(2.5, .5)]
    [InlineData(3.75, .15625)]
    [InlineData(5, 0)]
    [InlineData(8, 0)]
    public void ContactWeightUsesGapAlongTheSightline(float gap, float expected)
    {
        var face = FaceGeometryPlan.Build(Left, Right, [[]], [Matrix4x4.Identity]);
        var rim = new Vector3(0, 12, 27);
        var ray = Vector3.Normalize(rim);
        // A 2 mm sphere tangent to the sightline at a known distance behind the rim.
        var sample = Left + rim - gap * ray + 2 * new Vector3(0, ray.Z, -ray.Y);
        var lens = new LensPlan(face, [[sample]], [Matrix4x4.Identity], 0, 15);
        Assert.Equal(12, lens.Outline(lens.Left, 0).Y, 3);
        Assert.InRange(Math.Abs(expected - lens.Left.ControlWeight(0)), 0, .00001f);
        Assert.Equal(0, lens.Right.ControlWeight(0));
        if (gap >= 5) Assert.True(lens.Outline(lens.Left, 0, smoothed: true).Y > 12.5f);
        lens.SetPreview(60, true);
        Assert.InRange(Math.Abs(expected - lens.Right.ControlWeight(0)), 0, .00001f);
        for (int i = 0; i < LensPlan.RayCount; i++)
            Assert.Equal(lens.Outline(lens.Left, i, smoothed: true), lens.Outline(lens.Right, i, smoothed: true));
        lens.SetPreview(20, false);
        Assert.Equal(0, lens.Left.ControlWeight(0));
        Assert.Equal(10, lens.Outline(lens.Left, 0, smoothed: true).Y, 3);
    }

    [Fact]
    public void RedContactStaysFixedAndSmoothsGreenNeighborsAcrossTheSeam()
    {
        var face = FaceGeometryPlan.Build(Left, Right, [[]], [Matrix4x4.Identity]);
        var lens = new LensPlan(face, [[Left + new Vector3(0, 22, 27)]], [Matrix4x4.Identity], 0, 15);
        Assert.Equal(1, lens.Left.ControlWeight(0));
        Assert.Equal(20, lens.Outline(lens.Left, 0, smoothed: true).Y, 3);
        foreach (var index in new[] { 1, LensPlan.RayCount - 1 })
        {
            Assert.Equal(0, lens.Left.ControlWeight(index));
            Assert.Equal(30, lens.Outline(lens.Left, index).Length(), 3);
            Assert.InRange(lens.Outline(lens.Left, index, smoothed: true).Length(), 20.1f, 29.9f);
        }
    }

    [Fact]
    public void LensConfidenceCutoffAppliesToCenterAndRimHits()
    {
        var face = FaceGeometryPlan.Build(Left, Right, [[]], [Matrix4x4.Identity]);
        Vector3[] points = [Left + new Vector3(0, 0, 22), Right + new Vector3(0, 22, 27)];
        LensPlan Fit(byte support)
        {
            var shot = new RawDepthShot(points, [Vector3.UnitZ, Vector3.UnitZ], Left, Right,
                new(0, 0, 250), default, [support, support]);
            return new LensPlan(face, LensPlan.PrepareSightlines([shot], 0), [Matrix4x4.Identity], 0, 15, [shot]);
        }
        var weak = Fit(203);
        Assert.False(weak.Left.Blocked);
        Assert.Equal(30, weak.Outline(weak.Right, 0).Y, 3);
        Assert.Equal(0, weak.Right.ControlWeight(0));
        var strong = Fit(204);
        Assert.True(strong.Left.Blocked);
        Assert.Equal(20, strong.Outline(strong.Right, 0).Y, 3);
        Assert.Equal(1, strong.Right.ControlWeight(0));
    }

    [Theory]
    [InlineData(-35)]
    [InlineData(35)]
    public void OppositeHalfCannotBlockSightlinesOrPullTheNearSideDuringSmoothing(int yaw)
    {
        var face = FaceGeometryPlan.Build(Left, Right, [[]], [Matrix4x4.Identity]);
        var farEye = yaw < 0 ? Right : Left;
        // A reliable bridge sample surrounded on the pixel grid by wrong-side
        // returns that would otherwise shift it and block the opposite eye.
        var points = Enumerable.Repeat(farEye + 23 * Vector3.UnitZ, 9).ToArray();
        points[4] = new(5 * Math.Sign(yaw), 0, 27);
        var grid = new DepthPixelGrid(3, 3, Enumerable.Range(0, 9).ToArray(), -Vector3.UnitZ);
        var shot = new RawDepthShot(points, Enumerable.Repeat(Vector3.UnitZ, 9).ToArray(),
            Left, Right, new(0, 0, 250), new(yaw, 0), grid: grid);
        Assert.Equal(0, shot.Weights[0]);
        Assert.Equal(255, shot.Weights[4]);
        Assert.True(Vector3.Distance(CloudSmoothing.Apply(shot, 2)[4], points[4]) > 1);
        var prepared = LensPlan.PrepareSightlines([shot], 2);
        Assert.Equal(points[4], prepared[0][4]);
        var lens = new LensPlan(face, prepared, [Matrix4x4.Identity], 0, 15, [shot]);
        var near = yaw < 0 ? lens.Left : lens.Right;
        var far = yaw < 0 ? lens.Right : lens.Left;
        Assert.False(far.Blocked);
        Assert.Equal(25, lens.Outline(near, 12).X, 3);
        Assert.Equal(1, near.ControlWeight(12));
        Assert.Equal(30, lens.Outline(far, 12).X, 3);
    }

    [Fact]
    public void SightlinesExcludeWeakSamplesAndEyeArtifactsButKeepReliableOccluders()
    {
        var face = FaceGeometryPlan.Build(Left, Right, [[]], [Matrix4x4.Identity]);
        Vector3[] points = [new(-32, 0, 2.4f), new(-32, 0, 22), new(-32, 10, 18)];
        var shot = new RawDepthShot(points, [Vector3.UnitZ, Vector3.UnitZ, Vector3.UnitZ],
            Left, Right, new(0, 0, 250), default, [255, 60, 255]);
        Assert.True(shot.Weights[1] is > 0 and < 128);
        var lens = new LensPlan(face, [points], [Matrix4x4.Identity], 0, 15, [shot]);
        Assert.True(lens.HasOutline(lens.Left));
        Assert.InRange(lens.Outline(lens.Left, 0).Y, 11, 12);
        Assert.True(new LensPlan(face, [points], [Matrix4x4.Identity], 0, 15).Left.Blocked);
        Assert.False(new LensPlan(face, [[points[0]]], [Matrix4x4.Identity], 0, 15).Left.Blocked);
    }

    [Fact]
    public void EyeCentersUseAllAlignedPosesAndPupilsLookStraightAhead()
    {
        var origin = new Vector3(8, 12, -6);
        var turn = Matrix4x4.CreateRotationY(.2f) * Matrix4x4.CreateTranslation(2, 1, -3);
        Assert.True(Matrix4x4.Invert(turn, out var inverse));
        Vector3 Side(Vector3 p) => origin + Vector3.Transform(p, inverse);
        var shift = new Vector3(4, -5, 2);
        RawDepthShot[] shots =
        [
            new([], [], Side(Left + 3 * Vector3.UnitX), Side(Right), default, new(-35, 0)),
            new([], [], origin + Left, origin + Right, default, default),
            new([], [], origin + Left - shift, origin + Right - shift + 3 * Vector3.UnitY, default, new(35, 0)),
        ];
        var plan = FaceGeometryPlan.Build(origin + Left, origin + Right, [[], [], []],
            [turn, Matrix4x4.Identity, Matrix4x4.CreateTranslation(shift)], shots: shots);
        Assert.True(Vector3.Distance(plan.LeftEye.Center, origin + Left + Vector3.UnitX) < .001f);
        Assert.True(Vector3.Distance(plan.RightEye.Center, origin + Right + Vector3.UnitY) < .001f);
        Assert.Equal(plan.LeftEye.Center + 12 * Vector3.UnitZ, plan.LeftEye.Pupil);
        Assert.Equal(plan.RightEye.Center + 12 * Vector3.UnitZ, plan.RightEye.Pupil);
    }

    private static Vector3[] Face(bool partial = false)
    {
        var points = new List<Vector3>();
        for (int y = -53; y <= 67; y++)
        for (int x = -75; x <= 75; x++)
        {
            if (x * x / 5700f + y * y / 4900f > 1 || (x < -29 && y is >= -32 and <= -24) ||
                (partial && y is >= -18 and <= -14)) continue;
            float down = Math.Max(0, -y);
            float ridgeX = Math.Min(8, down / 4);
            float ridgeZ = 8 + Math.Max(0, 25 - Math.Abs(32 - down) * .8f);
            float z = 12 - x * x / 500f + ridgeZ * MathF.Exp(-MathF.Pow(x - ridgeX, 2) / 70);
            points.Add(new(x, y, z));
        }
        return points.ToArray();
    }

    [Fact]
    public void SectionsUseEyeAxesAndAlignedSamplesAndFollowAnAsymmetricTip()
    {
        var data = Face();
        var rotate = Matrix4x4.CreateRotationZ(.18f);
        var origin = new Vector3(3, -4, 6);
        Vector3 Head(Vector3 p) => Vector3.Transform(p, rotate) + origin;
        var offset = new Vector3(6, -2, 1);
        var plan = FaceGeometryPlan.Build(Head(Left), Head(Right),
            [data.Where(p => p.X < -10).Select(Head).ToArray(),
             data.Where(p => p.X >= -10).Select(p => Head(p) + offset).ToArray()],
            [Matrix4x4.Identity, Matrix4x4.CreateTranslation(-offset)]);
        Assert.InRange(Vector3.Distance(plan.ToHead(new(-32, 0, 0)), Head(Left)), 0, .001f);
        Assert.Equal(2, plan.LeftSection.Length);
        Assert.Single(plan.RightSection);
        Assert.All(plan.LeftSection.SelectMany(s => s), p => Assert.Equal(-32f, p.X, 3));
        Assert.All(plan.EyeLevel.SelectMany(s => s), p => Assert.Equal(0f, p.Y));
        Assert.InRange(plan.Ridge[0].X, -2, 2);
        Assert.Equal(plan.Ridge[^1], plan.Tip);
        Assert.InRange(plan.Tip!.Value.X, 6, 10);
        Assert.InRange(plan.Tip.Value.Y, -34, -30);
        Assert.InRange(plan.Tip.Value.Z, 41, 46);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SparseThreePoseRidgeRecoversMeasuredTipAndNoseQuads(bool steepUnderside)
    {
        var points = CurvedNose().Where(p => Math.Abs(p.X) > 25 ||
            ((int)p.X % 2 == 0 && (int)p.Y % 2 == 0 && p.Y != -14))
            .Select(p => steepUnderside && p.Y <= -28 ? p with { Z = p.Z - 14 } : p).ToArray();
        var clouds = new[] { points.Where(p => Math.Abs(p.X) <= 25).ToArray(),
            points.Where(p => p.X < -25).ToArray(), points.Where(p => p.X > 25).ToArray() };
        var plan = FaceGeometryPlan.Build(Left, Right, clouds, Enumerable.Repeat(Matrix4x4.Identity, 3).ToArray());
        var tip = Assert.IsType<Vector3>(plan.Tip);
        Assert.InRange(tip.Y, -30, -22);
        Assert.InRange(Math.Abs(tip.X), 0, 3);
        var anchors = plan.NoseAnchors!.Value;
        Assert.Equal(anchors.Upper, plan.Controls.Vertices[0]);
        Assert.Equal(anchors.Lower, plan.Controls.Vertices[plan.Controls.Columns]);
        Assert.Contains(plan.Controls.Quads, q => q.A == 0);
        Assert.Contains(plan.Controls.Quads, q => q.B == 0);
        var shot = new RawDepthShot(points, Enumerable.Repeat(Vector3.UnitZ, points.Length).ToArray(),
            Left, Right, new(0, 0, 250), default);
        if (!steepUnderside) RenderControls(plan, shot, "GeometryPlannerSparseRidge.png");
    }

    [Fact]
    public void MissingRowsLeaveAPartialTraceAndNoInventedTip()
    {
        var plan = FaceGeometryPlan.Build(Left, Right, [Face(true)], [Matrix4x4.Identity]);
        Assert.NotEmpty(plan.Ridge);
        Assert.Null(plan.Tip);
        Assert.Null(plan.NoseAnchors);
        Assert.True(plan.Ridge[^1].Y > -15);
        var empty = FaceGeometryPlan.Build(Left, Right, [[]], [Matrix4x4.Identity]);
        Assert.Empty(empty.Ridge);
        Assert.Empty(empty.EyeLevel);
        Assert.Empty(empty.UpperRidge);
        Assert.Empty(empty.Controls.Quads);
        Assert.Null(empty.ClosestToEyes);
    }

    private static Vector3[] OffsetBridge(bool foreheadGap = false)
    {
        var points = Face().Where(p => p.Y <= 0).Select(p =>
            p + new Vector3(6, 0, 10) * Math.Clamp(1 + p.Y / 32, 0, 1)).ToList();
        for (int y = 2; y <= 66; y += 2)
        for (int x = -74; x <= 74; x += 2)
        {
            if (x * x / 5700f + y * y / 4900f > 1 || foreheadGap && y is >= 12 and <= 16) continue;
            float z = 29 - .8f * Math.Min(y, 20) - x * x / 500f;
            points.Add(new(x - .25f, y, z));
            points.Add(new(x + .25f, y, z));
        }
        return points.ToArray();
    }

    [Fact]
    public void UpperTraceCentersAtTenMillimetersAndMarkerLiesInsideTheClosestSegment()
    {
        var plan = FaceGeometryPlan.Build(Left, Right, [OffsetBridge()], [Matrix4x4.Identity]);
        var upper = Assert.Single(plan.UpperRidge);
        Assert.Equal(plan.Ridge[0], upper[0]);
        Assert.InRange(upper[0].X, 4, 8);
        Assert.InRange(upper.Single(p => p.Y == 6).X, .1f, upper[0].X - .1f);
        Assert.All(upper.Where(p => p.Y >= 10), p => Assert.Equal(0f, p.X));
        Assert.Equal(66f, upper[^1].Y);
        // Above +10 mm the measured section is x = 0, z = 29 - 0.8y.
        float y = .8f * 29 / (1 + .8f * .8f);
        Assert.InRange(Vector3.Distance(plan.ClosestToEyes!.Value, new(0, y, 29 - .8f * y)), 0, .001f);
        Assert.Equal(plan.Ridge[^1], plan.Tip);
        var top = plan.ClosestToEyes.Value;
        var route = upper.Reverse().Concat(plan.Ridge.Skip(1)).Where(p => p.Y < top.Y).Prepend(top).ToArray();
        float total = route.Zip(route.Skip(1), Vector3.Distance).Sum();
        var anchors = plan.NoseAnchors!.Value;
        foreach (var (anchor, fraction) in new[] { (anchors.Upper, .1f), (anchors.Lower, .6f) })
        {
            int end = Array.FindIndex(route, p => p.Y <= anchor.Y);
            Assert.InRange(end, 1, route.Length - 1);
            var a = route[end - 1];
            var b = route[end];
            Assert.InRange(Vector3.Distance(anchor, Vector3.Lerp(a, b, (anchor.Y - a.Y) / (b.Y - a.Y))), 0, .001f);
            float travelled = route.Take(end).Zip(route.Skip(1).Take(end - 1), Vector3.Distance).Sum()
                + Vector3.Distance(a, anchor);
            Assert.Equal(fraction, travelled / total, 5);
        }
    }

    [Fact]
    public void UpperTraceResumesAfterMissingRowsWithoutPlacingAMarkerInTheGap()
    {
        var plan = FaceGeometryPlan.Build(Left, Right, [OffsetBridge(true)], [Matrix4x4.Identity]);
        Assert.Equal(2, plan.UpperRidge.Length);
        Assert.Equal(10f, plan.UpperRidge[0][^1].Y);
        Assert.Equal(18f, plan.UpperRidge[1][0].Y);
        Assert.Equal(66f, plan.UpperRidge[1][^1].Y);
        Assert.True(plan.ClosestToEyes!.Value.Y >= 18);
        Assert.Null(plan.NoseAnchors);
    }

    [Fact]
    public void TempleOffsetsFollowTheSurfaceAndEyeSectionsUseVerticalHeight()
    {
        var points = new List<Vector3>();
        for (int x = -86; x <= 86; x += 2)
        {
            float z = 15 - Math.Max(0, Math.Abs(x) - 52) * 1.5f;
            points.Add(new(x, -.25f, z));
            points.Add(new(x, .25f, z));
        }
        foreach (var eye in new[] { Left, Right })
        for (int y = -42; y <= (eye == Left ? 80 : 54); y += 2)
        {
            points.Add(eye + new Vector3(-.25f, y, 15 + y / 2f));
            points.Add(eye + new Vector3(.25f, y, 15 + y / 2f));
        }
        FaceGeometryPlan Build(IEnumerable<Vector3> samples) =>
            FaceGeometryPlan.Build(Left, Right, [samples.ToArray()], [Matrix4x4.Identity]);
        var plan = Build(points);
        Assert.Equal(4, plan.TempleLandmarks.Length);
        for (int i = 0; i < 4; i += 2)
        {
            var first = plan.TempleLandmarks[i];
            var second = plan.TempleLandmarks[i + 1];
            // The original inner point has x = ±52, z = 15. The outer was 30 mm along
            // the sloping temple from there. Both new positions must stay on the slope.
            float outerZ = 15 - 30 * 1.5f / MathF.Sqrt(1 + 1.5f * 1.5f);
            Assert.Equal(5f, first.Z, 3);
            Assert.Equal(52 + 10 / 1.5f, Math.Abs(first.X), 3);
            Assert.Equal(outerZ - 5, second.Z, 3);
            Assert.True(second.Z < first.Z && Math.Abs(second.X) > Math.Abs(first.X));
            Assert.Equal(15 - (Math.Abs(second.X) - 52) * 1.5f, second.Z, 3);
        }
        Assert.Equal(new Vector3[] { new(-32, -40, -5), new(-32, -20, 5),
            new(-32, 25, 27.5f), new(-32, 60, 45), new(32, -40, -5), new(32, -20, 5),
            new(32, 25, 27.5f), new(32, 44, 37) },
            plan.VerticalLandmarks);
        var gaps = Build(points.Where(p => Math.Abs(p.X) is < 50 or > 54 && p.Y is not (46 or -20)));
        Assert.Empty(gaps.TempleLandmarks);
        Assert.Equal(new float[] { -40, 25, 34, -40, 25, 34 }, gaps.VerticalLandmarks.Select(p => p.Y));
    }

    [Fact]
    public void OuterGreenLandmarksFollowSparseTemplesThatTurnBackTowardTheEar()
    {
        var points = CurvedNose().Where(p => Math.Abs(p.X) < 33).ToList();
        foreach (int side in new[] { -1, 1 })
        for (int y = -50; y <= 65; y++)
        for (int x = 33; x <= 92; x++)
        {
            if (x >= 60 && Math.Abs(y) <= 3) continue;
            // After x=62 the wall runs straight back. Many depths share one X.
            points.Add(new(side * Math.Min(x, 62), y, 15 - Math.Max(0, x - 56)));
        }
        var data = points.ToArray();
        var shot = new RawDepthShot(data, Enumerable.Repeat(Vector3.UnitZ, data.Length).ToArray(),
            Left, Right, new(0, 0, 250), default, data.Select(p => Math.Abs(p.X) >= 60 ? (byte)0 : byte.MaxValue).ToArray());
        var plan = FaceGeometryPlan.Build(Left, Right, [data], [Matrix4x4.Identity], shots: [shot]);
        Assert.Equal(4, plan.TempleLandmarks.Length);
        float outerZ = 15 - MathF.Sqrt(30 * 30 - 10 * 10) - 5;
        foreach (int side in new[] { -1, 1 })
        {
            var expected = new Vector3(side * 62, 0, outerZ);
            var outer = Assert.Single(plan.TempleLandmarks, p => Vector3.Distance(p, expected) < 1);
            Assert.Contains(outer, plan.Controls.Vertices.Skip(20));
        }
        var cropped = data.Where(p => p.X < 60 || p.Z >= -8).ToArray();
        var partial = FaceGeometryPlan.Build(Left, Right, [cropped], [Matrix4x4.Identity]);
        Assert.Equal(3, partial.TempleLandmarks.Length);
        Assert.DoesNotContain(partial.TempleLandmarks, p => p.X > 0 && p.Z < -8);
        RenderControls(plan, shot, "GeometryPlannerOuterGreen.png");
    }

    [Fact]
    public void EllipseLevelsIntersectMeasuredDepthAndUseDifferentUpperAndLowerHeights()
    {
        var plane = new List<Vector3>();
        for (int x = -110; x <= 110; x++)
        for (int y = -66; y <= 88; y++)
        {
            float scaledY = y * (y > 0 ? 1.25f : 100 / 60f);
            if (x * x + scaledY * scaledY + 100 <= 110 * 110 && x is not (>= 20 and <= 36))
                plane.Add(new(x, y, 10));
        }
        var plan = FaceGeometryPlan.Build(Left, Right, [plane.ToArray()], [Matrix4x4.Identity]);
        Assert.Equal(5, plan.Contours.Levels.Length);
        for (int i = 0; i < 5; i++)
        {
            var points = plan.Contours.Levels[i].SelectMany(s => new[] { s.A, s.B }).ToArray();
            Assert.NotEmpty(points);
            Assert.Contains(points, p => p.Y < 0);
            Assert.Contains(points, p => p.Y > 0);
            Assert.All(points, p =>
            {
                float sy = p.Y * (p.Y > 0 ? 1.25f : 100 / 60f);
                float r = MathF.Sqrt(p.X * p.X + sy * sy + 100);
                Assert.InRange(r, (i + 1) * 22 - (i == 4 ? 3.01f : .3f), (i + 1) * 22 + .1f);
                Assert.Equal(10, p.Z, 3);
                Assert.False(p.X is > 22 and < 34);
            });
        }
    }

    [Fact]
    public void IncreasingTempleRadiusFollowsTheCloudTowardTheBrow()
    {
        var points = new List<Vector3>();
        for (int y = -55; y <= 80; y++)
        for (int x = -90; x <= 90; x++)
        {
            float z = 15 - 1.5f * Math.Max(0, Math.Abs(x) - 48);
            float sy = y * (y > 0 ? 1.25f : 100 / 60f);
            if (x * x + sy * sy + z * z <= 10000) points.Add(new(x, y, z));
        }
        var plan = FaceGeometryPlan.Build(Left, Right, [points.ToArray()], [Matrix4x4.Identity]);
        var temples = plan.Contours.Arcs.Where(a => (a.FromStation, a.ToStation) is (2, 3) or (5, 6)).ToArray();
        Assert.Equal(2, temples.Length);
        foreach (var arc in temples)
        {
            var brow = arc.FromStation == 2 ? arc.To : arc.From;
            Assert.True(arc.FromStation == 2 ? arc.ToRadius > arc.FromRadius : arc.FromRadius > arc.ToRadius);
            var vertices = arc.Segments.SelectMany(s => new[] { s.A, s.B }).ToArray();
            Assert.Contains(arc.From, vertices);
            Assert.Contains(arc.To, vertices);
            for (float y = 0; y <= brow.Y; y += 3)
                Assert.Contains(vertices, p => Math.Abs(p.Y - y) < 2);
            foreach (var p in vertices)
            {
                float dg = Vector3.Distance(p, arc.From), db = Vector3.Distance(p, arc.To);
                float r = new Vector3(p.X, p.Y * (p.Y > 0 ? 1.25f : 100 / 60f), p.Z).Length();
                Assert.InRange(Math.Abs(r - float.Lerp(arc.FromRadius, arc.ToRadius, dg / (dg + db))), 0, .35f);
                Assert.InRange(Math.Abs(p.Z - (15 - 1.5f * Math.Max(0, Math.Abs(p.X) - 48))), 0, 3f);
            }
        }
    }

    [Fact]
    public void MissingInnerBridgeDepthLeavesEstimatedJoinsAtTheUpperNoseAnchor()
    {
        var points = OffsetBridge();
        var reference = FaceGeometryPlan.Build(Left, Right, [points], [Matrix4x4.Identity]);
        var anchor = reference.NoseAnchors!.Value.Upper;
        var weights = points.Select(p => MathF.Abs(p.X - anchor.X) < 14 && MathF.Abs(p.Y - anchor.Y) < 14
            ? (byte)0 : byte.MaxValue).ToArray();
        var shot = new RawDepthShot(points, Enumerable.Repeat(Vector3.UnitZ, points.Length).ToArray(),
            Left, Right, new(0, 0, 250), default, weights);
        var plan = FaceGeometryPlan.Build(Left, Right, [points], [Matrix4x4.Identity], shots: [shot]);
        var flanks = plan.Contours.InnerArcs.Where(a => a.FromStation == 0 || a.ToStation == 0).ToArray();
        Assert.Equal(2, flanks.Length);
        foreach (var flank in flanks)
        {
            float side = flank.FromStation == 0 ? 1 : -1;
            Assert.All(flank.Segments, e =>
                Assert.True(side * (e.A.X - anchor.X) >= -.001f && side * (e.B.X - anchor.X) >= -.001f));
            Assert.Contains(flank.Estimated, e => e.A == anchor || e.B == anchor);
            Assert.DoesNotContain(flank.Segments, e => e.A == anchor || e.B == anchor);
        }
    }

    private static Vector3[] CurvedNose()
    {
        var points = new List<Vector3>();
        for (int y = -58; y <= 80; y++)
        for (int x = -90; x <= 90; x++)
        {
            float baseZ = 7 - x * x / 450f - .04f * y - 2 * Math.Max(0, Math.Abs(x) - 48);
            float ridge = Math.Max(0, 40 - .65f * Math.Abs(y + 26));
            ridge += 4 * MathF.Exp(-MathF.Pow((y + 15) / 7f, 2));
            points.Add(new(x, y, baseZ + ridge * MathF.Exp(-x * x / 144f)));
        }
        return points.ToArray();
    }

    [Theory]
    [InlineData(0f, 5f)]
    [InlineData(7.5f, 12f)]
    public void NoseFlankAveragesNearbyCloudThroughAMissingTrianglePatch(float offset, float radius)
    {
        var points = CurvedNose();
        var reference = FaceGeometryPlan.Build(Left, Right, [points], [Matrix4x4.Identity]);
        static Vector3 FlankOrigin(FaceGeometryPlan geometry)
        {
            var anchors = geometry.NoseAnchors!.Value;
            var lower = anchors.Lower with { X = 0 };
            var axis = lower - (anchors.Upper with { X = 0 });
            var inward = Vector3.Normalize(new Vector3(0, -axis.Z, axis.Y));
            var blue = geometry.VerticalLandmarks.Where(p => p.Y == -40).ToArray();
            var midpoint = ((blue[0] + blue[1]) / 2) with { X = 0 };
            return lower + inward * (Vector3.Distance(lower, midpoint) / 3);
        }
        var origin = FlankOrigin(reference);
        var sparse = points.Where(p => p.X <= 0 || p.X > 26 ||
            Math.Abs(p.Y - origin.Y) > radius + 1 || Math.Abs(p.Z - origin.Z) > radius + 1).ToList();
        // A singleton by the center, then a cluster offset from the ray, then a second wall.
        sparse.Add(origin + new Vector3(1, 0, 0));
        sparse.AddRange(new[] { 19f, 21f, 23f }.Select(x => origin + new Vector3(x, offset + 1, 0)));
        var blob = new[] { new Vector3(8.5f, offset + 1, 0), new(10.5f, offset + 2, 0), new(12.5f, offset + 3, 0) };
        sparse.AddRange(blob.Select(d => origin + d));
        // Repeated samples in one voxel must not dominate the average.
        sparse.AddRange(Enumerable.Repeat(origin + blob[2], 15));
        var data = sparse.ToArray();
        var shot = new RawDepthShot(data, Enumerable.Repeat(Vector3.UnitZ, data.Length).ToArray(),
            Left, Right, new(0, 0, 250), default, data.Select(p => p.X > 0 && p.X < 26 ? (byte)0 : byte.MaxValue).ToArray());
        var plan = FaceGeometryPlan.Build(Left, Right, [data], [Matrix4x4.Identity], shots: [shot]);
        var sampledOrigin = FlankOrigin(plan);
        var weights = blob.Select(d => new Vector2(origin.Y + d.Y - sampledOrigin.Y, origin.Z + d.Z - sampledOrigin.Z))
            .Select(d => MathF.Pow(1 - d.LengthSquared() / (radius * radius), 2)).ToArray();
        var centroid = origin + (blob[0] * weights[0] + blob[1] * weights[1] + blob[2] * weights[2]) / weights.Sum();
        var flank = plan.Controls.Vertices[21]!.Value;
        Assert.Contains(flank, plan.AddedControls);
        Assert.InRange(Vector3.Distance(centroid, flank), 0, .01f);
        if (offset == 0) RenderControls(plan, shot, "GeometryPlannerSparseNose.png");
    }

    [Fact]
    public void MissingTempleThirdUsesNearbyZeroWeightSamples()
    {
        var points = CurvedNose();
        var complete = FaceGeometryPlan.Build(Left, Right, [points], [Matrix4x4.Identity]);
        static Vector3 TempleThird(FaceGeometryPlan p) =>
            p.Controls.Vertices[27]!.Value;
        var target = TempleThird(complete);
        Assert.Contains(target, complete.AddedControls);
        float DistanceXY(Vector3 p) => new Vector2(p.X - target.X, p.Y - target.Y).Length();
        var sparse = points.Where(p => DistanceXY(p) >= 7).ToArray();
        var shot = new RawDepthShot(sparse, Enumerable.Repeat(Vector3.UnitZ, sparse.Length).ToArray(),
            Left, Right, new(0, 0, 250), default, sparse.Select(p => DistanceXY(p) < 20 ? (byte)0 : byte.MaxValue).ToArray());
        var plan = FaceGeometryPlan.Build(Left, Right, [sparse], [Matrix4x4.Identity], shots: [shot]);
        var recovered = TempleThird(plan);
        Assert.Contains(recovered, plan.AddedControls);
        Assert.InRange(Vector3.Distance(recovered, target), .5f, 14f);
        Assert.Contains(sparse, p => Vector3.Distance(p, recovered) < 3 && DistanceXY(p) < 20);
        RenderControls(plan, shot, "GeometryPlannerAveragedTemple.png");
    }

    [Fact]
    public void PurpleControlsPinBothRimsAtMeasuredThirdsAndSurfaceControls()
    {
        var points = CurvedNose();
        var plan = FaceGeometryPlan.Build(Left, Right, [points], [Matrix4x4.Identity]);
        var controls = plan.Controls.Vertices;
        Assert.Equal(20, plan.Controls.Quads.Length);
        float Radius(Vector3 p) => new Vector3(p.X, p.Y * (p.Y > 0 ? 1.25f : 100 / 60f), p.Z).Length();
        var anchors = plan.NoseAnchors!.Value;
        var upperAnchor = anchors.Upper with { X = 0 };
        var lowerAnchor = anchors.Lower with { X = 0 };
        var axis = lowerAnchor - upperAnchor;
        var inward = Vector3.Normalize(new Vector3(0, axis.Z, -axis.Y));
        if (inward.Z > 0) inward = -inward;
        for (int rim = 0; rim < 2; rim++)
        {
            Vector3 At(int station) => controls[rim * 20 + station]!.Value;
            foreach (int side in new[] { -1, 1 })
            {
                int green = side == 1 ? 6 : 14;
                foreach (bool upper in new[] { true, false })
                for (int j = 1; j <= 2; j++)
                {
                    int direction = upper ? side : -side;
                    var blue = At(green + 3 * direction);
                    var p = At(green + j * direction);
                    Assert.Contains(p, plan.AddedControls);
                    float dg = Vector3.Distance(p, At(green)), db = Vector3.Distance(p, blue);
                    Assert.InRange(Math.Abs(dg / (dg + db) - j / 3f), 0, .001f);
                    Assert.InRange(Math.Abs(Radius(p) - float.Lerp(Radius(At(green)), Radius(blue),
                        upper ? (j - 1) / 2f : j / 3f)), 0, .02f);
                }
                var eye = At(side == 1 ? 2 : 18);
                Assert.Contains(eye, plan.AddedControls);
                var eighth = Vector3.Lerp(At(17), At(3), side == 1 ? .875f : .125f);
                Assert.Equal(eighth.X, eye.X, 3);
                Assert.Equal(eighth.Y, eye.Y, 3);
                var nose = At(side == 1 ? 1 : 19);
                var anchor = rim == 0 ? upperAnchor : lowerAnchor;
                var blueMidpoint = ((At(3) + At(17)) / 2) with { X = 0 };
                var origin = anchor + inward * (Vector3.Distance(anchor, blueMidpoint) / 3);
                Assert.True(plan.AddedControls.Contains(nose),
                    $"Missing nasal ray from {origin} on rim {rim}, side {side}; wire vertex {nose}");
                var radialOffset = new Vector2(nose.Y - origin.Y, nose.Z - origin.Z);
                Assert.InRange(radialOffset.Length(), 0, 5);
                Assert.InRange(side * nose.X, 0, Math.Abs(eye.X));
            }
            var forehead = At(10);
            Assert.Contains(forehead, plan.AddedControls);
            Assert.Equal(0, forehead.X, 3);
            var mid = (At(9) + At(11)) / 2;
            var directionUp = (controls[29]!.Value + controls[31]!.Value
                - controls[9]!.Value - controls[11]!.Value) / 2;
            Assert.InRange(Math.Abs(Vector3.Dot(forehead - mid, Vector3.Normalize(directionUp))), 0, .01f);
            Assert.True(forehead.Z >= mid.Z);
        }
        Assert.Equal(26, plan.AddedControls.Length);
        var shot = new RawDepthShot(points, Enumerable.Repeat(Vector3.UnitZ, points.Length).ToArray(),
            Left, Right, new(0, 0, 250), default);
        RenderControls(plan, shot, "GeometryPlannerControls.png");
    }

    [Fact]
    public void RelaxationLocksLandmarksAndProjectsSharedFourByFourQuads()
    {
        var points = CurvedNose();
        var plan = FaceGeometryPlan.Build(Left, Right, [points], [Matrix4x4.Identity]);
        var start = plan.Controls;
        var relaxed = plan.Relax(1);
        Assert.Same(start, plan.Relax(0));
        float Bending(FaceQuadMesh mesh)
        {
            float sum = 0;
            for (int rim = 0; rim < 2; rim++)
            for (int col = 0; col < 20; col++)
            {
                Vector3 At(int c) => mesh.Vertices[rim * 20 + (c + 20) % 20]!.Value;
                sum += (At(col - 1) - 2 * At(col) + At(col + 1)).LengthSquared();
            }
            return sum;
        }
        Assert.True(Bending(relaxed) < Bending(start));
        foreach (int green in new[] { 6, 14, 26, 34 })
        {
            float Turn(FaceQuadMesh mesh)
            {
                var p = mesh.Vertices[green]!.Value;
                var incoming = Vector3.Normalize(p - mesh.Vertices[green - 1]!.Value);
                var outgoing = Vector3.Normalize(mesh.Vertices[green + 1]!.Value - p);
                return MathF.Acos(Math.Clamp(Vector3.Dot(incoming, outgoing), -1, 1));
            }
            Assert.True(Turn(relaxed) < Turn(start), $"Green control {green}: {Turn(start)} to {Turn(relaxed)} radians");
        }
        Assert.Contains(Enumerable.Range(0, 40), i => Vector3.Distance(start.Vertices[i]!.Value, relaxed.Vertices[i]!.Value) > .5f);
        var interpolated = relaxed.Interpolate();
        Assert.Equal(16 * relaxed.Quads.Length, interpolated.Quads.Length);
        foreach (int orange in new[] { 0, relaxed.Columns })
            Assert.True(Vector3.Distance(start.Vertices[orange]!.Value, relaxed.Vertices[orange]!.Value) > .05f);
        var chordMid = (relaxed.Vertices[6]!.Value + relaxed.Vertices[7]!.Value) / 2;
        Assert.True(Vector3.Distance(chordMid, interpolated.Vertices[6 * 4 + 2]!.Value) > .05f);
        var projected = plan.Project(relaxed);
        Assert.Equal(80, projected.Columns);
        Assert.Equal(5, projected.Rows);
        Assert.InRange(projected.Quads.Length, 200, 320);
        for (int i = 0; i < 40; i++)
        {
            if (i % 20 is 3 or 6 or 9 or 11 or 14 or 17) Assert.Equal(start.Vertices[i], relaxed.Vertices[i]);
            Assert.Equal(relaxed.Vertices[i], interpolated.Vertices[i / 20 * 4 * 80 + i % 20 * 4]);
        }
        Assert.Contains(projected.Quads, q => q.A % 80 == 79 && q.B % 80 == 0);
        bool displacedAlongObliqueNormal = false;
        for (int col = 0; col < 20; col++)
        {
            var sample = projected.Vertices[2 * 80 + col * 4 + 2];
            if (!sample.HasValue) continue;
            var seed = interpolated.Vertices[2 * 80 + col * 4 + 2]!.Value;
            if (new Vector2(seed.X - sample.Value.X, seed.Y - sample.Value.Y).Length() < .25f) continue;
            if (points.Any(p => Vector3.Distance(p, sample.Value) < 3)) displacedAlongObliqueNormal = true;
        }
        Assert.True(displacedAlongObliqueNormal);
        Assert.Same(projected, projected.Smooth(0));
        var smooth = projected.Smooth(1);
        Assert.Equal(projected.Quads, smooth.Quads);
        Assert.Equal(projected.Vertices.Select(p => p.HasValue), smooth.Vertices.Select(p => p.HasValue));
        Assert.Contains(projected.Vertices.Zip(smooth.Vertices), pair => pair.First is { } p && pair.Second is { } q &&
            Vector3.Distance(p, q) > .25f);
    }

    [Fact]
    public void RoundedShellExportsClosedOrientedTrianglesAndSurfaceObjKeepsQuads()
    {
        var points = CurvedNose();
        var plan = FaceGeometryPlan.Build(Left, Right, [points], [Matrix4x4.Identity]);
        var projected = plan.Project(plan.Relax(.75f));
        var surface = projected.Smooth(1);
        Assert.NotEqual(surface.Vertices, projected.Smooth(2).Vertices);
        var shell = MaskShell.Extrude(surface, 3);
        using var obj = new MemoryStream();
        MaskShell.WriteObj(obj, surface);
        var lines = System.Text.Encoding.UTF8.GetString(obj.ToArray()).Split('\n');
        Assert.Equal(surface.Quads.Length, lines.Count(line => line.StartsWith("f ")));
        Assert.All(lines.Where(line => line.StartsWith("f ")), line => Assert.Equal(5, line.Split(' ').Length));
        using var stl = new MemoryStream();
        MaskShell.WriteStl(stl, shell);
        stl.Position = 80;
        using var reader = new BinaryReader(stl);
        uint triangles = reader.ReadUInt32();
        Assert.Equal((uint)shell.Quads.Length * 2, triangles);
        Assert.Equal(84L + 50L * triangles, stl.Length);
        var edges = new Dictionary<(Vector3, Vector3), int>();
        double volume = 0;
        Vector3 Point() => new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        for (int i = 0; i < triangles; i++)
        {
            var n = Point(); var a = Point(); var b = Point(); var c = Point();
            reader.ReadUInt16();
            Assert.InRange(n.Length(), .999f, 1.001f);
            volume += Vector3.Dot(a, Vector3.Cross(b, c)) / 6;
            foreach (var edge in new[] { (a,b), (b,c), (c,a) })
                edges[edge] = edges.GetValueOrDefault(edge) + 1;
        }
        Assert.True(volume > 0);
        Assert.All(edges, edge =>
        {
            Assert.Equal(1, edge.Value);
            Assert.Equal(1, edges[(edge.Key.Item2, edge.Key.Item1)]);
        });
    }

    private static void RenderControls(FaceGeometryPlan plan, RawDepthShot shot, string file)
    {
        var cloud = new RawPointCloudView(new SoftwareImagePipeline().CreateImage(), [shot], shot.Center);
        var page = new GeometryPlannerExample(cloud);
        page.Show(plan);
        using var services = new ServiceCollection().AddSingleton<IRuntime>(new TestPlatform())
            .AddSingleton<Xui.Core.DI.IDeviceInfo>(new TestDeviceInfo()).BuildServiceProvider();
        using var window = new Window(services) { DisplayArea = new(0, 0, 390, 490),
            Content = new Border { Content = new Xui.ToolKit.UI.Design.DesignSystemView(page), BackgroundColor = Colors.White } };
        var doc = new SVGDocument { Content = window.RootView, Size = (390, 490), FontUris = Xui.Core.Fonts.Inter.URIs };
        using var png = File.Create(Path.Combine(AppContext.BaseDirectory, file));
        doc.WritePng(png);
    }

    [Fact]
    public void PlannerRendersFittedMaskAndLandmarksDuringRotation()
    {
        var points = OffsetBridge().Select(p =>
            p with { Z = p.Z - 2.8f * Math.Max(0, Math.Abs(p.X) - 48) }).ToArray();
        var shot = new RawDepthShot(points, Enumerable.Repeat(Vector3.UnitZ, points.Length).ToArray(),
            Left, Right, new(0, 0, 250), default);
        RawCaptureGuideTest.SyntheticCamera().Colorize(shot, Matrix4x4.CreateTranslation(0, 0, .25f));
        var cloud = new RawPointCloudView(new SoftwareImagePipeline().CreateImage(), [shot], shot.Center);
        FaceQuadMesh? surfaceDownload = null, shellDownload = null;
        var settings = new ScanSettings();
        var page = new GeometryPlannerExample(cloud, settings)
        {
            Export = (solid, mesh) => { if (solid) shellDownload = mesh; else surfaceDownload = mesh; }
        };
        var plan = FaceGeometryPlan.Build(Left, Right, [points], [Matrix4x4.Identity], shots: [shot]);
        Assert.Equal(4, plan.TempleLandmarks.Length);
        Assert.Equal(8, plan.VerticalLandmarks.Length);
        var vertices = plan.Controls.Vertices;
        var anchors = plan.NoseAnchors!.Value;
        Assert.NotEqual(plan.ClosestToEyes, anchors.Upper);
        Assert.NotEqual(plan.Tip, anchors.Lower);
        Assert.Equal(anchors.Upper, vertices[0]);
        Assert.Equal(anchors.Lower, vertices[plan.Controls.Columns]);
        Assert.All(plan.TempleLandmarks.Concat(plan.VerticalLandmarks), landmark => Assert.Contains(landmark, vertices));
        var masked = new RawDepthShot(points, shot.Normals, Left, Right, shot.Camera, default,
            points.Select(p => p.X < -40 ? (byte)0 : byte.MaxValue).ToArray());
        var partial = FaceGeometryPlan.Build(Left, Right, [points], [Matrix4x4.Identity], shots: [masked]);
        var leftControls = plan.AddedControls.Where(p => p.X < -49).ToArray();
        Assert.NotEmpty(leftControls);
        Assert.All(leftControls, expected => Assert.Contains(partial.AddedControls,
            p => Vector3.Distance(p, expected) < 1));
        Assert.All(plan.AddedControls.Where(p => p.X > 0), p => Assert.Contains(p, partial.AddedControls));
        var absent = points.Where(p => p.X >= -40).ToArray();
        var emptyTemple = FaceGeometryPlan.Build(Left, Right, [absent], [Matrix4x4.Identity]);
        Assert.DoesNotContain(emptyTemple.AddedControls, p => p.X < -49);
        RenderControls(partial, masked, "GeometryPlannerLowConfidenceTemple.png");
        Assert.Contains(partial.Contours.Arcs, arc => arc.Estimated.Length > 0);
        Assert.DoesNotContain(partial.Contours.Arcs.SelectMany(a => a.Segments),
            e => e.A.X < -49 || e.B.X < -49);
        page.Show(plan);
        var clock = new PlannerClock();
        using var services = new ServiceCollection().AddSingleton<TimeProvider>(clock).AddSingleton<IRuntime>(new TestPlatform())
            .AddSingleton<Xui.Core.DI.IDeviceInfo>(new TestDeviceInfo()).BuildServiceProvider();
        using var window = new Window(services) { DisplayArea = new(0, 0, 390, 490), Content = new Border { Content = new Xui.ToolKit.UI.Design.DesignSystemView(page), BackgroundColor = Colors.White } };
        var doc = new SVGDocument { Content = window.RootView, Size = (390, 490), FontUris = Xui.Core.Fonts.Inter.URIs };
        Assert.Equal(anchors.Upper, plan.Contours.InnerArcs[0].From);
        Assert.Equal(anchors.Lower, plan.Contours.Arcs[0].From);
        foreach (var rim in new[] { plan.Contours.Arcs, plan.Contours.InnerArcs })
        {
            Assert.Equal(8, rim.Length);
            foreach (var arc in rim)
            {
                var samples = arc.Segments.SelectMany(s => new[] { s.A, s.B }).ToArray();
                var edges = arc.Segments.Concat(arc.Estimated).ToArray();
                Assert.Contains(edges, e => e.A == arc.From);
                Assert.Contains(edges, e => e.B == arc.To);
                Assert.Equal(arc.To, rim[(arc.FromStation + 1) % 8].From);
                Assert.NotEmpty(samples);
                Assert.All(samples, p =>
                {
                    float dg = Vector3.Distance(p, arc.From), db = Vector3.Distance(p, arc.To);
                    float r = new Vector3(p.X, p.Y * (p.Y > 0 ? 1.25f : 100 / 60f), p.Z).Length();
                    Assert.InRange(Math.Abs(r - float.Lerp(arc.FromRadius, arc.ToRadius, dg / (dg + db))), 0, .6f);
                });
            }
        }
        var front = doc.ToSVG();
        Assert.Contains("Control mesh", front);
        Assert.DoesNotContain("#71DFDE", front);
        Assert.DoesNotContain("#FFA8EE", front);
        Assert.Contains("#C073FF", front);
        Assert.Equal(2, front.Split("#A8AEB5").Length - 1);
        Assert.Equal(2, front.Split("#FFAA43").Length - 1);
        Assert.DoesNotContain("#FFDC48", front);
        Assert.DoesNotContain("#FF39D8", front);
        Assert.DoesNotContain("Show mask wireframe", front);
        Assert.All(plan.AddedControls, p => Assert.Contains(p, vertices));
        Assert.Equal((double)cloud.Frame.Width * 5 / 8, (double)cloud.Frame.Height, 2);
        using (var png = File.Create(Path.Combine(AppContext.BaseDirectory, "GeometryPlannerFront.png"))) doc.WritePng(png);
        void Touch(TouchPhase phase, Point p)
        {
            var e = new TouchEventRef([new Touch { Index = 1, Phase = phase, Position = p }]);
            window.OnTouch(ref e);
        }
        var a = cloud.LocalToGlobal(cloud.Frame.Center);
        var b = new Point(a.X + cloud.Frame.Width / 4, a.Y);
        Touch(TouchPhase.Start, a); Touch(TouchPhase.Move, b); Touch(TouchPhase.End, b);
        Assert.Equal(45, (double)cloud.Yaw, 3);
        Assert.NotEqual(front, doc.ToSVG());
        using var profile = File.Create(Path.Combine(AppContext.BaseDirectory, "GeometryPlannerTurn.png"));
        doc.WritePng(profile);
        View Control(string id)
        {
            View? Find(View parent)
            {
                if (parent.Id == id) return parent;
                for (int i = 0; i < parent.Count; i++)
                    if (Find(parent[i]) is { } match) return match;
                return null;
            }
            var control = Find(page);
            Assert.True(control is not null, $"Missing {id} on geometry planner");
            return control;
        }
        void Tap(string id, float part = .5f)
        {
            var control = Control(id);
            var position = control.LocalToGlobal(new(control.Frame.Left + control.Frame.Width * part, control.Frame.Center.Y));
            Touch(TouchPhase.Start, position); Touch(TouchPhase.End, position);
            clock.FinishPress();
        }
        Tap("Geometry.Next");
        var initial = doc.ToSVG();
        Assert.Contains("75%", initial);
        Assert.Contains("Topology refinement", initial);
        Tap("Geometry.Relaxation", .9f);
        var adjusted = doc.ToSVG();
        Assert.NotEqual(initial, adjusted);
        using (var png = File.Create(Path.Combine(AppContext.BaseDirectory, "GeometryPlannerRefinement.png"))) doc.WritePng(png);
        Tap("Geometry.Next");
        var final = doc.ToSVG();
        Assert.Contains("Projected surface", final);
        Assert.DoesNotContain("#C073FF", final);
        Assert.DoesNotContain("#A8AEB5", final);
        Assert.DoesNotContain("#FFAA43", final);
        Assert.DoesNotContain("<image", final);
        Assert.DoesNotContain("Purple and orange relaxation", final);
        Assert.Contains("Mesh smooth", final);
        Assert.Contains("100%", final);
        using (var png = File.Create(Path.Combine(AppContext.BaseDirectory, "GeometryPlannerProjected.png"))) doc.WritePng(png);
        Tap("Geometry.MeshSmooth", .98f);
        Assert.NotEqual(final, doc.ToSVG());
        using (var png = File.Create(Path.Combine(AppContext.BaseDirectory, "GeometryPlannerSmoothed.png"))) doc.WritePng(png);
        Tap("Geometry.MeshSmooth", .5f);
        Assert.Equal(final, doc.ToSVG());
        Tap("Geometry.Next");
        var thick = doc.ToSVG();
        Assert.Contains("3.0 mm", thick.Replace(',', '.'));
        Assert.Contains("Download surface (OBJ)", thick);
        Assert.Contains("Download shell (STL)", thick);
        using (var png = File.Create(Path.Combine(AppContext.BaseDirectory, "GeometryPlannerShell.png"))) doc.WritePng(png);
        Tap("Geometry.Thickness", .75f);
        Assert.NotEqual(thick, doc.ToSVG());
        Tap("Geometry.DownloadSurface"); Tap("Geometry.DownloadStl");
        Assert.NotNull(surfaceDownload); Assert.NotNull(shellDownload);
        Assert.True(shellDownload.Quads.Length > 2 * surfaceDownload.Quads.Length);
        var previousShell = shellDownload;
        page.Open(ScanStage.Preview);
        var preview = doc.ToSVG();
        Assert.Contains("Mask preview", preview);
        Assert.Equal(2, preview.Split("#779EFF").Length - 1);
        Assert.Equal(2, preview.Split("#E2F3FF").Length - 1);
        Assert.DoesNotContain("Download shell", preview);
        using (var png = File.Create(Path.Combine(AppContext.BaseDirectory, "GeometryPlannerPreview.png")))
        {
            doc.WritePng(png);
            png.Position = 0;
            var rgba = PngDecoder.LoadRGBA(png, out _, out _);
            int facePixels = 0, maskPixels = 0;
            for (int i = 0; i < rgba.Length; i += 4)
            {
                if (rgba[i] > rgba[i + 2] + 60) facePixels++;
                if (rgba[i + 2] > rgba[i] + 70) maskPixels++;
            }
            Assert.True(facePixels > 500);
            Assert.True(maskPixels > 500);
        }
        Touch(TouchPhase.Start, b); Touch(TouchPhase.Move, a); Touch(TouchPhase.End, a);
        Assert.Equal(0, (double)cloud.Yaw, 3);
        Assert.NotEqual(preview, doc.ToSVG());
        using (var png = File.Create(Path.Combine(AppContext.BaseDirectory, "GeometryPlannerEyes.png")))
        {
            doc.WritePng(png);
            png.Position = 0;
            var rgba = PngDecoder.LoadRGBA(png, out int width, out _);
            float scale = (float)cloud.Frame.Height / 150;
            int y = (int)cloud.Frame.Center.Y;
            foreach (var eye in new[] { Left, Right })
            {
                int x = (int)(cloud.Frame.Center.X + eye.X * scale);
                bool OutlineAt(int column)
                {
                    int i = (y * width + column) * 4;
                    return rgba[i] > 170 && rgba[i + 1] > 200 && rgba[i + 2] > 220;
                }
                int radius = (int)MathF.Round(12 * scale);
                Assert.Contains(Enumerable.Range(x - radius - 1, 3), OutlineAt);
                Assert.Contains(Enumerable.Range(x + radius - 1, 3), OutlineAt);
            }
        }
        Tap("Geometry.Next");
        // OffsetBridge is a continuous sheet, including a strip 22 mm in
        // front of each eye center. With full confidence it blocks both eyes.
        var blocked = doc.ToSVG();
        Assert.Contains("Center sightline blocked", blocked);
        Assert.DoesNotContain("#FFDD63", blocked);
        using (var png = File.Create(Path.Combine(AppContext.BaseDirectory, "GeometryPlannerLensBlocked.png"))) doc.WritePng(png);
        // Simulate low-confidence returns over the two eye openings only.
        for (int i = 0; i < points.Length; i++)
        {
            var p = points[i];
            if (Math.Abs(Math.Abs(p.X) - 32) < 12 && p.Y is >= -12 and <= 8)
                shot.Weights[i] = 0;
        }
        page.Open(ScanStage.Lens);
        var lens = doc.ToSVG();
        Assert.Contains("Straight ahead", lens);
        Assert.Contains("15.0 mm", lens.Replace(',', '.'));
        Assert.Equal(2, lens.Split("#FFDD63").Length - 1);
        Assert.Equal(2, lens.Split("#FFF4BB").Length - 1);
        Assert.Contains("Lens shape", lens);
        Assert.Contains("Fixed", lens);
        Assert.Contains("Free", lens);
        Assert.True(lens.Split("#41FFA0").Length > 4);
        Assert.Contains("Asymmetric", lens);
        Assert.Contains("6.0 cm", lens.Replace(',', '.'));
        Assert.Equal(2, lens.Split("#BFC4CA").Length - 1);
        using (var png = File.Create(Path.Combine(AppContext.BaseDirectory, "GeometryPlannerLens.png"))) doc.WritePng(png);
        var pad = Control("Geometry.EyePosition");
        Point OnPad(float x, float y) => pad.LocalToGlobal(new(pad.Frame.Left + pad.Frame.Width * x,
            pad.Frame.Top + pad.Frame.Height * y));
        // Drag past both corners while captured. The eye offset must stop at the pad limits.
        Touch(TouchPhase.Start, OnPad(.66f, .45f));
        Touch(TouchPhase.Move, OnPad(-.1f, -.1f));
        Assert.Equal(new EyeOffset(-10, 5), settings.EyeOffset);
        Touch(TouchPhase.Move, OnPad(1.05f, 1.05f));
        Touch(TouchPhase.End, OnPad(1.05f, 1.05f));
        Assert.Equal(new EyeOffset(5, -5), settings.EyeOffset);
        Assert.NotEqual(lens, doc.ToSVG());
        Tap("Geometry.ResetEyes");
        Assert.Equal(default, settings.EyeOffset);
        Assert.Equal(lens, doc.ToSVG());
        Tap("Geometry.Symmetry");
        var symmetric = doc.ToSVG();
        Assert.Contains("shorter limit", symmetric);
        Assert.Contains("Lens shape", symmetric);
        using (var png = File.Create(Path.Combine(AppContext.BaseDirectory, "GeometryPlannerLensSymmetric.png"))) doc.WritePng(png);
        Tap("Geometry.LensDiameter", .01f);
        var zero = doc.ToSVG();
        Assert.Contains(">0.0 cm", zero.Replace(',', '.'));
        Assert.DoesNotContain("#FFDD63", zero);
        Assert.DoesNotContain("#BFC4CA", zero);
        Assert.DoesNotContain("#FFF4BB", zero);
        Assert.DoesNotContain("Lens shape", zero);
        Tap("Geometry.LensDiameter", .99f);
        Assert.Contains("10.0 cm", doc.ToSVG().Replace(',', '.'));
        Tap("Geometry.Symmetry");
        Assert.Contains("Asymmetric", doc.ToSVG());
        Tap("Geometry.Gaze", .01f);
        Tap("Geometry.LensDistance", .01f);
        var up = doc.ToSVG();
        Assert.Contains("10° up", up);
        Assert.Contains(">0.0 mm", up.Replace(',', '.'));
        Tap("Geometry.LensDistance", .5f);
        Assert.Contains("10.0 mm", doc.ToSVG().Replace(',', '.'));
        Tap("Geometry.Gaze", .99f);
        Tap("Geometry.LensDistance", .99f);
        Touch(TouchPhase.Start, a); Touch(TouchPhase.Move, b); Touch(TouchPhase.End, b);
        var down = doc.ToSVG();
        Assert.Equal(2, down.Split("#FFDD63").Length - 1);
        Assert.Contains("30° down", down);
        Assert.Contains("20.0 mm", down.Replace(',', '.'));
        Assert.Contains("10.0 cm", down.Replace(',', '.'));
        using (var png = File.Create(Path.Combine(AppContext.BaseDirectory, "GeometryPlannerLensTurn.png"))) doc.WritePng(png);
        Touch(TouchPhase.Start, OnPad(.66f, .45f));
        Touch(TouchPhase.Move, OnPad(.35f, .35f));
        Touch(TouchPhase.End, OnPad(.35f, .35f));
        Assert.True(settings.EyeOffset.ForwardMm < 0 && settings.EyeOffset.UpMm > 0);
        var moved = doc.ToSVG();
        Assert.Contains("Back", moved);
        Assert.NotEqual(down, moved);
        using (var png = File.Create(Path.Combine(AppContext.BaseDirectory, "GeometryPlannerEyeOffset.png"))) doc.WritePng(png);
        page.Open(ScanStage.Preview);
        Assert.DoesNotContain("#FFDD63", doc.ToSVG());
        Tap("Geometry.Next");
        Assert.Equal(moved, doc.ToSVG());
        Tap("Geometry.ResetEyes");
        Assert.Equal(down, doc.ToSVG());
        page.Open(ScanStage.Relax);
        doc.ToSVG();
        Tap("Geometry.Relaxation", .01f);
        page.Open(ScanStage.Shell);
        doc.ToSVG();
        Tap("Geometry.DownloadStl");
        Assert.NotEqual(previousShell.Vertices, shellDownload.Vertices);
        page.Show(partial);
        Assert.Contains("#6CE1D0", doc.ToSVG());
        using var gap = File.Create(Path.Combine(AppContext.BaseDirectory, "GeometryPlannerGap.png"));
        doc.WritePng(gap);
    }
}
