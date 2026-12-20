using Xui.Apps.DemoApp.Pages.FaceModels;
using System.Text.Json;

namespace Xui.Tests.DemoApp.HeadFit;

internal static class HeadExport
{
    internal static void Write(string dir, HeadSurface mesh, Anatomy plan, FitReport report, RegisteredFrame[] frames, ViewAgreement agreement)
    {
        Directory.CreateDirectory(dir);
        string FileName(string name) => Path.Combine(dir, name);
        string inverse = FileName("Inverse.obj");
        if (report.Patch is { } patch)
            patch.Write(inverse);
        else if (File.Exists(inverse))
            throw new InvalidOperationException("Stale inverse in output folder. Choose a fresh review folder.");
        var ids = new int[HeadSurface.Count];
        for (int i = 0; i < mesh.Active.Length; i++)
            ids[mesh.Active[i]] = i + 1;
        using (var obj = File.CreateText(FileName("Surface.obj")))
        using (var csv = File.CreateText(FileName("Support.csv")))
        {
            obj.WriteLine("# Open measured surface in mm. Eye midpoint origin, +X left, +Y up, +Z forward.");
            csv.WriteLine("vertex,u,v,frames,viewMask,scatterMm,smoothingMm,region,splitMm,signedMm,proudMm,action,angleRangeMm");
            foreach (int i in mesh.Active)
            {
                var v = mesh.Nodes[i];
                var m = report.Map[i]!;
                obj.WriteLine(FormattableString.Invariant($"v {v.Point.X:F5} {v.Point.Y:F5} {v.Point.Z:F5}"));
                csv.WriteLine(FormattableString.Invariant($"{ids[i]},{HeadSurface.U(i)},{HeadSurface.Y(i)},{v.Frames},{v.Views},{v.Spread:F4},{v.Smoothing:F4},{m.Region},{m.SplitMm:F4},{m.SignedMm:F4},{m.ProudMm:F4},{m.Action},{agreement.Range[i]:F4}"));
            }
            foreach (int i in mesh.Active)
            {
                var n = mesh.Nodes[i].Normal;
                obj.WriteLine(FormattableString.Invariant($"vn {n.X:F6} {n.Y:F6} {n.Z:F6}"));
            }
            foreach (var (a, b, c) in mesh.Faces)
                obj.WriteLine($"f {ids[a]}//{ids[a]} {ids[b]}//{ids[b]} {ids[c]}//{ids[c]}");
        }
        object? Anchor(Anatomy.Hit? h) => h is null ? null : new
        {
            h.Point,
            Triangle = new[] { ids[h.Face.A], ids[h.Face.B], ids[h.Face.C] },
            h.Barycentric
        };
        var data = new
        {
            Version = 2,
            ViewAgreement = new { agreement.Pairs, agreement.Paths, agreement.Samples },
            Units = "mm",
            Axes = "Eye midpoint / +X wearer left / +Y up / +Z forward",
            Vertices = mesh.Active.Length,
            Triangles = mesh.Faces.Count,
            Registration = frames.Select(f => new
            {
                f.Index,
                f.Fit.Accepted,
                f.Fit.Overlap,
                ErrorMm = float.IsFinite(f.Fit.ErrorMm) ? f.Fit.ErrorMm : (float?)null,
                f.ToLocal
            }),
            plan.Eyes,
            Landmarks = plan.Marks.ToDictionary(p => p.Key, p => Anchor(p.Value)),
            Guides = plan.Paths.ToDictionary(g => g.Name, g => g.Samples.Select(Anchor)),
            plan.Sight,
            report.Seating,
            report.Drift,
            report.Split,
            report.HeldOut,
            Inverse = report.Patch?.Audit,
            SplitInverse = report.SplitPatch?.Audit
        };
        var options = new JsonSerializerOptions { IncludeFields = true, WriteIndented = true };
        File.WriteAllText(FileName("Anatomy.json"), JsonSerializer.Serialize(data, options));
        var doc = Review.Document(mesh, plan);
        File.WriteAllText(FileName("Anatomy.svg"), doc.ToSVG());
        using (var png = File.Create(FileName("Anatomy.png")))
            doc.WritePng(png);

        // The HTML viewer has no dependencies, network requests or file permissions.
        using var resource = typeof(HeadExport).Assembly.GetManifestResourceStream("HeadFit.Viewer.html")!;
        using var reader = new StreamReader(resource);
        var scene = new
        {
            vertices = mesh.Active.Select(i =>
            {
                var v = mesh.Nodes[i];
                var m = report.Map[i]!;
                var p = v.Point;
                var n = v.Normal;
                float index = m.Action switch { "Exclude" => 1, "Relief" => 2, "Inspect" => 3, _ => 0 };
                return new[] { p.X, p.Y, p.Z, n.X, n.Y, n.Z, m.SplitMm ?? -1, index, v.Frames, m.ProudMm ?? -99, m.SignedMm ?? -99, agreement.Range[i] ?? -1 }
                    .Select(x => MathF.Round(x, 3));
            }),
            faces = mesh.Faces.SelectMany(t => new[] { ids[t.A] - 1, ids[t.B] - 1, ids[t.C] - 1 }),
            marks = plan.Marks.ToDictionary(p => p.Key, p => p.Value.Point),
            agreement.Paths,
            agreement.Samples,
            paths = plan.Paths.ToDictionary(g => g.Name, g => g.Samples.Select(h => h?.Point)),
            plan.Sight,
            report.Seating,
            report.Drift,
            report.Split,
            report.HeldOut,
            Inverse = report.SplitPatch?.Audit
        };
        options = new JsonSerializerOptions(options) { WriteIndented = false };
        File.WriteAllText(FileName("Review.html"), reader.ReadToEnd().Replace("/*SCENE*/", JsonSerializer.Serialize(scene, options)));
    }
}
