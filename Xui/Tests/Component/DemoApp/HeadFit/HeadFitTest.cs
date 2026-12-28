using System.Numerics;
using System.Text.Json;
using Xui.Apps.DemoApp.Pages.FaceModels;
using Xunit.Abstractions;
using static Xui.Apps.DemoApp.Pages.FaceModels.HeadSurface;

namespace Xui.Tests.DemoApp.HeadFit;

public class HeadFitTest(ITestOutputHelper log)
{
    private static void VerifySheet(HeadSurface mesh)
    {
        Assert.NotEmpty(mesh.Faces);
        var directed = new HashSet<(int, int)>();
        foreach (var (a, b, c) in mesh.Faces)
        {
            Assert.True(directed.Add((a, b)) && directed.Add((b, c)) && directed.Add((c, a)));
            var p = mesh.Nodes[a].Point;
            Assert.True(Vector3.Cross(mesh.Nodes[b].Point - p, mesh.Nodes[c].Point - p).LengthSquared() > 1e-10f);
        }
        var starts = new HashSet<int>();
        foreach (var (a, b) in directed)
            if (!directed.Contains((b, a)))
                Assert.True(starts.Add(a));
    }

    [Fact]
    public void RecoversKnownSurfaceAndKeepsRealGaps()
    {
        var model = Phantom.Create();
        var frames = RegisteredFrame.Align(model, _ => true);
        Assert.All(frames, f => Assert.True(f.Fit.Accepted));
        var mesh = Build(frames);
        VerifySheet(mesh);
        var plan = new Anatomy(mesh);
        var agreement = new ViewAgreement(mesh, plan, frames);
        foreach (var row in agreement.Paths)
            log.WriteLine($"GUIDE: {row}");
        var errors = mesh.Active.Select(k => mesh.Nodes[k].Point)
            .Where(p => Math.Abs(p.X) < 49 && Math.Abs(p.Y) < 53)
            .Select(p => Math.Abs(Phantom.Z(p.X, p.Y) - p.Z)).Order().ToArray();
        foreach (var group in mesh.Active.Select(k => mesh.Nodes[k].Point).Where(p => Math.Abs(p.X)<49 && Math.Abs(p.Y)<53)
            .GroupBy(p=>FitReport.Region(p,mesh.EyeHalfSpan)))
        {
            var diff = group.Select(p => p.Z - Phantom.Z(p.X,p.Y)).ToArray();
            log.WriteLine($"PHANTOM: {group.Key} bias {diff.Average():F3} p95 {diff.Select(Math.Abs).Order().ElementAt((int)(.95 * diff.Length)):F3}");
        }
        log.WriteLine($"PHANTOM: {errors.Length} points, p95 {errors[(int)(.95 * errors.Length)]}");
        foreach (var mark in plan.Marks)
            log.WriteLine($"LANDMARK: {mark.Key} {mark.Value.Point}");
        var index = new SeatProbe.TriangleIndex(mesh);
        Assert.Null(index.Intersect(new Vector3(-19, 45, 10), Vector3.UnitZ));
        foreach (var hit in plan.Marks.Values)
        {
            var (i, j, k) = hit.Face;
            var normal = Vector3.Normalize(Vector3.Cross(mesh.Nodes[j].Point - mesh.Nodes[i].Point,
                mesh.Nodes[k].Point - mesh.Nodes[i].Point));
            foreach (float d in new[] { -1f, 0, 1f })
                Assert.InRange(index.Intersect(hit.Point - d * normal, normal) ?? 10, d - .001f, d + .001f);
        }
        var patch = Assert.IsType<InversePatch>(InversePatch.Create(plan, plan));
        var edges = new HashSet<(int, int)>();
        foreach (var (a, b, c) in patch.Faces)
            Assert.True(edges.Add((a, b)) && edges.Add((b, c)) && edges.Add((c, a)));
        Assert.True(edges.All(e => edges.Contains((e.Item2, e.Item1))));
        Assert.Equal(2, patch.Points.Count - edges.Count / 2 + patch.Faces.Count);
        Assert.InRange(patch.Audit.MaxInterpolationMm, 0, 1);
        // Even an isolated missing patch must prevent a fabricated contact face.
        var missing = Build(frames.Where(f => f.Index % 5 == 0 || f.Index % 5 == 1).ToArray());
        missing.Faces.RemoveAll(t => Math.Abs(U(t.A)) < 6 && Y(t.A) is > 27 and < 33);
        Assert.Null(InversePatch.Create(new Anatomy(missing), plan));
        var doc = Review.Document(mesh, plan);
        string svg = doc.ToSVG();
        Assert.Contains("Surface landmarks", svg);
        Assert.Contains("<image ", svg);
        Assert.Contains("Nose ridge", svg);
        Assert.Contains("Audio estimate", svg);
        Assert.Contains("VR perimeter", svg);
        var heldOut = RegisteredFrame.Align(model, i => i % 5 % 2 == 1);
        var report = new FitReport(mesh, plan, Build(RegisteredFrame.Align(model, i => i % 5 % 2 == 0)), Build(heldOut), heldOut, agreement);
        Assert.True(report.SplitPatch is { Audit.P95NormalMm: < 1 });
        var seating = JsonSerializer.SerializeToElement(report.Seating, new JsonSerializerOptions { IncludeFields = true });
        Assert.Equal(13, seating.GetProperty("Trials").GetArrayLength());
        Assert.True(seating.GetProperty("Trials")[0].GetProperty("Transform").GetProperty("M11").GetSingle() == 1);
        Assert.True(seating.GetProperty("Reference").GetProperty("VR").EnumerateArray()
            .Any(point => point.ValueKind == JsonValueKind.Object && point.TryGetProperty("X", out _)));
        Assert.Equal(report.Seating.Reference["VR"].Length, seating.GetProperty("Reference").GetProperty("VR").GetArrayLength());
        Assert.Equal(report.Seating.Reference["VR"].Length,
            seating.GetProperty("Trials")[0].GetProperty("Depths").GetProperty("VR").GetArrayLength());
        foreach (var name in new[] { "LeftGoggle", "RightGoggle", "VR" })
        {
            var depths = report.Seating.Trials.Single(t => t.Pose == "In 1 mm").Depths[name].OfType<float>().Order().ToArray();
            Assert.True(depths.Length > 200 && depths[depths.Length / 2] > .5f);
        }
        Assert.Contains(report.Seating.Trials[0].Depths["VR"], d => d is null);
        Assert.True(report.Drift["NoseRoot"] is < 1 && report.Drift["NoseTip"] is < 1);
        Assert.Contains(report.Map, m => m is { Action: "Exclude", Region: "Orbit" });
        Assert.Contains(report.Map, m => m is { Action: "Relief", Region: "Nose" });
        Assert.Contains(report.Map, m => m is { Action: "Inspect", SplitMm: null });
        Assert.All(mesh.Active.Where(k => agreement.Range[k] is null or > 1),
            k => Assert.True(report.Map[k]!.Action is "Inspect" or "Exclude"));
        if (Environment.GetEnvironmentVariable("XUI_SYNTHETIC_OUTPUT") is { Length: > 0 } dir)
            HeadExport.Write(dir, mesh, plan, report, frames, agreement);
        Assert.True(errors.Length > 11000);
        Assert.InRange(errors[(int)(.95 * errors.Length)], 0, .5f);
        Assert.Contains(agreement.Paths, p => p.Name == "VR" && p.OnMesh < p.Samples && p.Compared > 400);
        Assert.Contains(agreement.Paths, p => p.Name == "Ridge" && p.Compared > 60 && p.P95Mm < .5f);
        Assert.Contains(agreement.Paths, p => p.Name.EndsWith("Audio") && p.Compared == 0 && p.PeakMm is null);
        Assert.Null(plan.Over(-19, 45));
        Assert.InRange(plan.Marks["NoseTip"].Point.X, 2, 4);
        Assert.InRange(plan.Marks["NoseTip"].Point.Y, -37, -32);
        Assert.InRange(plan.Marks["NoseRoot"].Point.Y, 2, 9);
        Assert.All(mesh.Active, k =>
        {
            var n = mesh.Nodes[k];
            Assert.InRange(n.Normal.Length(), .999f, 1.001f);
            Assert.InRange(n.Frames, 2, 15);
            var (u, r) = Chart(n.Point);
            Assert.InRange(Vector3.Distance(n.Point, Position(u, n.Point.Y, r)), 0, .001f);
        });
        foreach (var mark in plan.Marks.Values.Concat(plan.Paths.SelectMany(g => g.Samples).OfType<Anatomy.Hit>()))
        {
            var (i, j, k) = mark.Face;
            var w = mark.Barycentric;
            var p = w.X * mesh.Nodes[i].Point + w.Y * mesh.Nodes[j].Point + w.Z * mesh.Nodes[k].Point;
            Assert.InRange(Vector3.Distance(p, mark.Point), 0, .001f);
        }
        Assert.Equal(96, plan.Sight.Count);
        Assert.All(plan.Sight, ray =>
        {
            Assert.InRange(ray.HalfAngleDegrees, 0, 75.001f);
            Assert.Equal(27, ray.AtPlane.Z, 3);
        });
        Assert.Contains(plan.Sight, s => s.Limited);
        Assert.Contains(plan.Sight, s => !s.Limited);
        foreach (var name in new[] { "LeftGoggle", "RightGoggle", "VR", "LeftStrap", "RightStrap",
            "LeftArm", "RightArm", "LeftAudio", "RightAudio" })
            Assert.Contains(plan.Paths, g => g.Name == name && g.Samples.Any(h => h is not null));
    }

    [Fact]
    public void PrivateReplay()
    {
        if (Environment.GetEnvironmentVariable("XUI_PRIVATE_FACE_MODEL") is not { Length: > 0 } path)
            return;
        var model = FaceModelFile.Load(path);
        var frames = RegisteredFrame.Align(model, _ => true);
        var mesh = Build(frames);
        VerifySheet(mesh);
        log.WriteLine($"FIT: {mesh.Active.Length} vertices {mesh.Faces.Count} faces");
        var even = Build(RegisteredFrame.Align(model, i => i % 5 % 2 == 0));
        var heldOut = RegisteredFrame.Align(model, i => i % 5 % 2 != 0);
        var odd = Build(heldOut);
        var plan = new Anatomy(mesh);
        var agreement = new ViewAgreement(mesh, plan, frames);
        foreach (var row in agreement.Paths)
            log.WriteLine($"GUIDE: {row}");
        var report = new FitReport(mesh, plan, even, odd, heldOut, agreement);
        foreach (var trial in report.Seating.Trials)
        {
            var depths = trial.Depths["VR"].OfType<float>().Order().ToArray();
            if (depths.Length > 0) log.WriteLine($"SEAT: {trial.Pose} {depths.Length} {depths[0]:F2} {depths[depths.Length/2]:F2} {depths[^1]:F2}");
        }
        log.WriteLine($"INVERSE: {report.Patch?.Audit} split {report.SplitPatch?.Audit}");
        foreach (var mark in report.Drift)
            log.WriteLine($"MARK: {mark.Key} {mark.Value:F2}");
        foreach (var row in report.Split)
            log.WriteLine($"FIT: {row}");
        foreach (var row in report.HeldOut)
            log.WriteLine($"RAW: {row}");
        if (Environment.GetEnvironmentVariable("XUI_HEAD_REVIEW") == "1")
        {
            var folder = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(path)!, "Review")).FullName;
            HeadExport.Write(folder, mesh, plan, report, frames, agreement);
        }
        if (Environment.GetEnvironmentVariable("XUI_HEAD_REPEAT") is { Length: > 0 } second)
        {
            var repeat = FaceModelFile.Load(second);
            Assert.NotEqual(model.Created, repeat.Created);
            var registered = RegisteredFrame.Align(repeat, _ => true);
            Assert.All(registered, f => Assert.True(f.Fit.Accepted));
            var other = Build(registered);
            VerifySheet(other);
            // Keep each capture anchored to its own tracked eyes. No fit
            // between captures can hide head-pose or eye reference drift.
            var comparison = new FitReport(mesh, plan, mesh, other, registered, agreement);
            var values = new { comparison.Seating, comparison.Drift, Regions = comparison.Split, comparison.HeldOut, Inverse = comparison.SplitPatch?.Audit };
            string json = JsonSerializer.Serialize(values, new JsonSerializerOptions { WriteIndented = true, IncludeFields = true });
            log.WriteLine($"REPEAT: {comparison.SplitPatch?.Audit}");
            if (Environment.GetEnvironmentVariable("XUI_HEAD_REVIEW") == "1")
                File.WriteAllText(Path.Combine(Path.GetDirectoryName(path)!, "Review", "Repeat.json"), json);
        }
        Assert.True(report.SplitPatch is { Audit.P95NormalMm: < 1 });
        foreach (string mark in new[] { "NoseTip", "NoseRoot" })
            Assert.True(report.Drift.TryGetValue(mark, out var drift) && drift is <= 1);
        Assert.All(frames, f => Assert.True(f.Fit.Accepted));
    }
}
