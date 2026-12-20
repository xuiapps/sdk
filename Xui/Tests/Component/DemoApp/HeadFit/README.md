# Head surface experiments

Run from the repository root with .NET 10. The normal component test builds an analytic phantom with an asymmetric nose, view offsets, noise, outliers and a deliberate gap. To inspect that synthetic example, set an output folder.

```sh
XUI_SYNTHETIC_OUTPUT="$TMPDIR/xui-head-synthetic" \
dotnet test Xui/Tests/Component/Xui.Tests.Component.csproj \
    --filter FullyQualifiedName~HeadFitTest.RecoversKnownSurfaceAndKeepsRealGaps
```

## Local capture

Use a private, unshared directory. The folder below and everything under it is ignored by Git. Model files, derived meshes, images, HTML, JSON, measurements and detailed logs are sensitive. Keep them out of CI artifacts, snapshots, pull requests and shared storage. The replay test reads only the explicit model path. It writes files beside that model only with the review flag set.

```sh
XUI_PRIVATE_FACE_MODEL="$PWD/Xui/Tests/Component/DemoApp/Private/face.xuiface" \
XUI_HEAD_REVIEW=1 \
dotnet test Xui/Tests/Component/Xui.Tests.Component.csproj \
    --filter FullyQualifiedName~HeadFitTest.PrivateReplay
```

Open `Review/Review.html` offline and drag to turn, scroll to zoom, or hover for a point measurement. `Anatomy.svg` and `Anatomy.png` are static views. Each replay with output enabled replaces this model directory’s review. Keep unrelated captures in separate directories. To compare another acquisition, also set `XUI_HEAD_REPEAT` to its absolute path. The comparison uses the two independent tracked eye frames, with no registration between acquisitions. The optional `Repeat.json` contains landmark drift, region and inverse-patch results for that run.

## Geometry

1. The first participating front frame defines the origin between the eyes, with +X toward the tracked left eye, +Y superior and +Z anterior. Lengths are millimeters. The existing robust point-to-plane ICP solver registers each other frame against an upper-face patch that excludes the center of each orbit. Before fitting, both source and reference are reduced to trimmed 3 mm cell centers to avoid a bias toward foreground noise. Rejected fits contribute no samples.
2. A chart fans across the nose and curves around each temple. Each frame splats onto its own grid. Camera incidence and sample support weight a median and a robust mean within 4 mm of it. Two supporting frames are required. The filter uses symmetric pairs and bounded bilateral normal displacement in 3D. A 5 × 5 neighbourhood of radial scatter estimates controls smoothing strength, preserving more curvature where observations agree. A single sheet represents only the visible outer surface. It cannot resolve folds behind an ear or inside a nostril.
3. Triangles join measured nodes with short edges. Disconnected islands and boundary pinches are removed. `Surface.obj` is the open measured sheet. Its vertex order matches `Support.csv` with one-based indices. View mask bits 1, 2 and 4 follow the three file bursts. Scatter is radial, smoothing is cumulative travel, and signed differences run from the first split toward the second along the combined normal.
4. `Anatomy.json` carries transforms, landmark positions, one-based triangle corners and barycentric weights. Use stable names across runs. Vertex indices belong to a single mesh. NoseTip is the local crest maximum below the eyes. NoseRoot is the local minimum on the central ridge near eye level. Missing extrema remain absent. The ridge can deviate from the midline near the tip. Brow points are surface prominences above the eyes. The tracked eye positions come from the front reference.
5. The goggles and VR perimeter use projected curves. Arms and straps use side projections. The auricular patch is a lateral prominence relative to the temple. The audio estimate centers a 54 × 72 mm inspection ellipse there. Missing intersections are null. These dimensions and curves are adjustable starting assumptions. The guides do not form manufactured components.
6. Sight tests 48 radial half-planes per eye. Each assumed pupil is 12 mm forward of the eye center. We ignore the inner 6 mm of lateral radius and project the closest angular obstruction onto a common plane another 15 mm forward. The search caps at 75° off axis. Dashed sectors simply reached that limit. Occlusion, tracking uncertainty and missing skin constrain this geometric estimate. It does not measure peripheral vision.

## Interpreting fit

The first split uses frames 1, 3 and 5 in each burst. The second uses frames 2 and 4. Each split aligns independently. Split statistics compare shared chart nodes along the combined normal. Raw statistics compare second-group samples with a local tangent plane on the first surface. The overlap count matters alongside percentiles. Shared calibration or pose bias can survive both comparisons.

Use **Camera agreement** to check how well the three angles agree after rigid registration. Each five-frame burst is reconstructed separately with no further alignment. The viewer reports the maximum absolute pairwise difference along the local normal. Gray means unsupported. Each guide sample requires the same pair of angles to support all three triangle corners. The table counts samples rather than arc length. Two angles sharing a calibration error can still agree.

The v2 analysis JSON includes view-pair statistics by region, guide summaries and individual sample differences under `ViewAgreement`. A pair's bias is the median signed displacement of the second surface relative to the first, along the combined normal. Camera indices follow file order. The captured .xuiface format remains v1.

Contact review flags the orbit for exclusion, samples without two comparable camera angles or with over 1 mm disagreement, other unsupported or inconsistent samples for inspection, and the nose or locally prominent points for potential relief. Prominence is height above neighbours in a 3.5–5.5 mm ring. The 0.45 mm prominence and 1 mm uncertainty cutoffs are exploratory. Clearance subtracts a chosen normal offset from the signed split difference. Positive residuals indicate geometric interference. Measuring actual pressure requires tissue and pad compliance, contact area, retention load and a physical check.

`Inverse.obj` is a closed zero-clearance geometric check of a central T-shaped patch. A 0.5 mm grid samples the forehead and bridge and extends 4 mm along +Z. Missing supports suppress the patch. `SplitInverse` tests triangle centroids of the first group's inverse against the second group. `Inverse` uses all frames for the inverse, so it shares data with the comparison. The private checks flag split nose landmark displacement or split inverse 95th-percentile deviation above the 1 mm target. A passing result cannot establish absolute scale, print accuracy, comfort or a safe wearable fit.

## Rigid seating experiment

Select **Seating** to test a proposed surface path against the second reconstruction. Each guide comes from the first split. Its nominal points and interpolated unit normals move together. The 13 positions cover neutral, individual ±1 mm translations along X, Y and Z, and ±1° rotations about each axis through the eye midpoint. The viewer maps results back onto the stationary guide so the affected locations stay visible. A normal offset can be applied on top of each rigid pose.

For each sample, the probe intersects the nearest target triangle along the transformed normal within ±4 mm, excluding backfaces and hits over 60° from normal incidence. Positive signed distance means the second surface protrudes into the first. Negative distance means a gap. Missing intersections remain null. The sample plot follows stored guide order. It does not imply uniform spacing by arc length. The 0.25 mm and 1 mm bands are visual thresholds. These rigid line probes cannot measure tissue pressure or predict a seal across a finite-width pad.

`Seating.Reference` in the analysis JSON holds first-split positions. Each trial stores a row-vector transform and signed millimeters by guide sample before any viewer offset. Where a second capture is supplied, `Repeat.json` includes the same probes across full acquisitions.
