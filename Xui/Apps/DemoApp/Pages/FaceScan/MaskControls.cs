using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

internal static class MaskControls
{
    internal static FaceQuadMesh Build(FaceGeometryPlan plan, (Vector3? Inner, Vector3? Outer) leftTemple,
        (Vector3? Inner, Vector3? Outer) rightTemple, MaskSurface surface, ControlSurface measured,
        CancellationToken token, out Vector3[] addedControls)
    {
        addedControls = [];
        if (plan.VerticalLandmarks.Length < 2) return FaceQuadMesh.Empty;
        var inner = plan.RimStations(false, leftTemple.Inner, rightTemple.Inner);
        var outer = plan.RimStations(true, leftTemple.Outer, rightTemple.Outer);
        static Vector3 Sagittal(Vector3 p) => p with { X = 0 };
        static Vector3? Midpoint(Vector3? a, Vector3? b) =>
            a.HasValue && b.HasValue ? Sagittal((a.Value + b.Value) / 2) : null;
        static Vector3 Perpendicular(Vector3 delta, int forward)
        {
            var n = new Vector3(0, -delta.Z, delta.Y);
            if (n.Z * forward < 0) n = -n;
            return n.LengthSquared() > .0001f ? Vector3.Normalize(n) : default;
        }

        var nearBrow = Midpoint(inner[3], inner[5]);
        var farBrow = Midpoint(outer[3], outer[5]);
        var foreheadRay = nearBrow.HasValue && farBrow.HasValue
            ? Perpendicular(farBrow.Value - nearBrow.Value, 1) : default;
        var noseRay = plan.NoseAnchors is { } anchors
            ? Perpendicular(Sagittal(anchors.Lower) - Sagittal(anchors.Upper), -1) : default;
        var purple = new List<Vector3>();

        // Both rims use the same station order. From cheek to cheek there are
        // seven columns: blue, under-eye, nose flank, ridge, flank, under-eye, blue.
        Vector3?[] Refine(Vector3?[] baseHits, bool outside)
        {
            var ellipse = outside ? plan.Contours.Arcs : plan.Contours.InnerArcs;
            int[] stations = [0, 3, 6, 9, 10, 11, 14, 17];
            var hits = new Vector3?[20];
            for (int i = 0; i < stations.Length; i++) hits[stations[i]] = baseHits[i];
            hits[0] = outside ? plan.Tip : plan.ClosestToEyes;
            void Control(int station, Vector3? hit)
            {
                hits[station] = hit;
                if (hit is not { } p) return;
                purple.Add(p);
            }

            var brow = outside ? farBrow : nearBrow;
            Control(10, brow.HasValue && foreheadRay != default ? measured.Ray(brow.Value, foreheadRay) : null);
            var cheekMid = Midpoint(baseHits[1], baseHits[7]);
            Vector3? flankOrigin = null;
            if (baseHits[0] is { } ridgeAnchor && cheekMid.HasValue && noseRay != default)
            {
                var center = Sagittal(ridgeAnchor);
                flankOrigin = center + noseRay * (Vector3.Distance(center, cheekMid.Value) / 3);
            }
            foreach (int side in new[] { 1, -1 })
            {
                int greenIndex = side == 1 ? 2 : 6;
                int cheekIndex = side == 1 ? 1 : 7;
                int browIndex = side == 1 ? 3 : 5;
                int greenStation = stations[greenIndex];
                if (baseHits[greenIndex] is { } green)
                {
                    for (int j = 1; j <= 2; j++)
                    {
                        token.ThrowIfCancellationRequested();
                        float t = j / 3f;
                        if (baseHits[browIndex] is { } blue)
                            Control(greenStation + side * j, measured.Third(plan, green, blue, t, (j - 1) * .5f, ellipse));
                        if (baseHits[cheekIndex] is { } cheek)
                            Control(greenStation - side * j, measured.Third(plan, green, cheek, t, t, ellipse));
                    }
                }
                if (baseHits[1] is { } right && baseHits[7] is { } left)
                {
                    var p = Vector3.Lerp(left, right, side == 1 ? .875f : .125f);
                    Control(side == 1 ? 2 : 18, measured.Ray(p with { Z = -150 }, Vector3.UnitZ));
                    if (flankOrigin is { } origin)
                        Control(side == 1 ? 1 : 19, surface.AverageNearRay(origin, side * Vector3.UnitX, Math.Abs(p.X)));
                }
            }
            return hits;
        }

        var innerControls = Refine(inner, false);
        var outerControls = Refine(outer, true);
        addedControls = purple.ToArray();
        return new FaceQuadMesh(20, 2, [.. innerControls, .. outerControls]);
    }
}
