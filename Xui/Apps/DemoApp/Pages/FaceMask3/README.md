# Face Mask 3

Open **Device Info → Face Mask 3** on a TrueDepth iPhone. Hold the phone
upright, keep your face centered and stay 18–25 cm from the front camera.
Move the cyan ring onto the single white target. Tap anywhere when the
guide turns green, then hold still until the bottom strip advances.

| Head target in the guide | Yaw | Pitch |
| --- | --- | --- |
| Center | 0° | 10° down |
| Left | 32° left | 10° up |
| Right | 32° right | 10° up |

Each tap collects five distinct depth frames and samples camera color at
the corresponding pixels. A gap in depth delivery, lost
tracking or a move outside the allowed pose pauses the count. The camera
stops after the third burst. Processing runs locally in memory. This example
does not save frames or modify the separate Face model capture library.

Each burst is registered and fused independently. The two fused side
surfaces are matched to the center on the rigid upper face. Those transforms
are applied to the original frames for a final robust fusion. Colors use
the same accepted depth observations and viewing-angle weights. A missing
color sample contributes only geometry. Drag to rotate the result and
pinch to zoom.

Thin light gray lines trace three sections through the measured mesh.
One runs around the head at the average eye height. The other two run
vertically through the eyes. The fourth gray line follows the existing
asymmetric nose ridge. Missing triangles leave gaps in the sections.

Labels use the wearer's left and right, so **L** appears on the right in
the front view. The center row follows the section around the temples.

| Landmark | Left inner / outer | Right inner / outer |
| --- | --- | --- |
| Top | LTI / LTO | RTI / RTO |
| Center | LCI / LCO | RCI / RCO |
| Bottom | LBI / LBO | RBI / RBO |

**NI** and **NO** mark the inner and outer nose anchors. Each oval has
seven landmarks. A single span connects each cheek to its nose anchor.
At 2× zoom, **NIL** and **NIR** identify the wearer's left and right inner
nose handles. Other handles use the anchor name and a number. Labels
move to avoid nearby points and text as the face rotates.

- Blue points mark the brow, forehead and cheeks. Each green temple point
  starts at the first outward crossing of the eye-height section at a
  straight-line distance of 35 mm (inner) or 55 mm (outer) from its eye.
  Each pair then shares its mean Z. The mesh supplies X independently on
  each side at that depth, so final distances can differ on asymmetric faces.
- Temple handles point straight up and down along Y. Each extends
  two-thirds of the vertical gap to its brow or cheek.
- The inner cheeks share a horizontal section 25 mm below eye height and
  the outer cheeks share one 45 mm below. A pair can move together by up
  to 3 mm to find coverage. Each cheek's handles share the tangent fitted
  to its section within 4 mm either side of the anchor. The outward handle
  covers two-thirds of the X gap to the temple. The inward handle measures
  two-fifths of the 3D distance between the two cheeks on that oval.
- **RTI** and **LTI** share a horizontal plane 25 mm above eye height.
  At each anchor both handles lie along the intersection of this plane
  and the face tangent plane, using the interpolated mesh normal.
  **RTI1** and **LTI1** each measure one-third of the distance between
  the two anchors. **RTI2** and **LTI2** extend
  along their tangents by half the distance to the corresponding
  inner temple (**RCI** or **LCI**) projected onto the horizontal XZ plane.
- **RTO** and **LTO** share the average height of their two independent
  hits near 60 mm above eye height. Each has its own section plane,
  perpendicular to the line from that anchor to its inner brow. Both
  handles follow the tangent where the plane cuts the face. The inward
  length is one-quarter of the distance between **RTO** and **LTO**.
  The outward length is half the distance to the matching outer temple
  (**RCO** or **LCO**) projected into XZ.
- Follow the measured ridge from the dip toward the tip for 5 mm to **NI**.
  Continue to **NO** by the vertical gap between cheek rows plus 5 mm.
  At the usual heights this puts **NO** 25 mm past **NI**. If the ridge
  ends before an anchor, leave that anchor unplaced.
  When there is no distinct dip, the ridge nearest the eye midpoint
  supplies the root. A gap elsewhere on the ridge does not discard an
  anchor that has its own measured support.
- The teal outer oval surrounds two eye openings. Thick gray highlights
  the original inner oval across **RTI–LTI** and **RJ–NI–LJ**.
  The pink curves around the temples and cheeks belong to both layouts.
- **RJ** and **LJ** mark the junctions at Bézier parameter 2/3 from each
  inner cheek toward **NI**. Each eye loop follows the original oval from
  its junction through the cheek and temple to the brow. The purple return
  curve reuses the inward brow handle. At the junction, reflect the
  retained cheek segment's last de Casteljau handle across the junction.
  This matches direction and speed between the cheek segment and the
  new link when both run from 0 to 1. The original oval stays intact.
- Red shows an alternative cutout between the brows and the junctions.
  One-third of the way from **NI** to the ridge at inner brow height,
  offset 3 mm to either side along X for **RX** and **LX**. Their upper
  handles extend 6 mm toward the brow and their lower handles extend
  3 mm toward the nose, parallel to the slope of that line.
- Green outlines possible nose pads. Start at **RJ** or **LJ** on the
  red curve's tangent and rejoin the pink curve two-thirds of the way
  along the junction-to-cheek arc.
  Split that purple segment at its Bézier parameter midpoint. The
  tangent there is the normal of the pad construction plane. Intersect
  a circle of radius 10 mm in that plane with the measured face and
  choose the hit most closely aligned with the corresponding eye.
  A thin white line connects the split point to **RNP** or **LNP**.
  The white eye circles show the assumed 24 mm diameter. If a side has
  no valid eye-facing hit, its curve stays purple. Zoom to 2× for
  guide names and 3× for handles.
- Small dots show the Bézier handles. Each matches its anchor color and
  connects to it with a thin gray line. The yellow handles extend sideways
  at the ridge anchor's height and depth. Each **NI** handle measures
  one-sixth of the **RBI**–**LBI** span. Each **NO** handle measures
  one-fifth of the **RBO**–**LBO** span. If one cheek is missing, the remaining
  side uses the horizontal span between the eye columns. Pinch to inspect
  the handles. The scan does not measure tissue stiffness or pressure.

## Quad topology

Tap **Next** to see only the outer oval, both eye openings and the white
eye outlines on the scan. Both sliders start at 50%. The bridge slider
blends the purple brow return toward red. The pad slider blends the
junction-to-cheek section toward green, leaving the rest unchanged.
Each original cubic is split to match the guide's two spans. Blending
their corresponding handles keeps the joins tangent throughout the range.
At 0% the purple shape is unchanged. At 100% the opening follows the guide.
The pad vertex travels linearly along the white segment, so 50% means
5 mm of travel in 3D. The mesh keeps this vertex on the eye boundary.

Tap **Next** to inspect the raw mesh. Each temple strip starts with the
straight edge from the inner brow to the outer brow. Sweep around
the side of the eye through the paired temple points and stop at
the straight edge between the cheek points.

| Side | First row | Shared temple row | Last row |
| --- | --- | --- | --- |
| Wearer's right | RTI–RTO | RCI–RCO | RBI–RBO |
| Wearer's left | LTI–LTO | LCI–LCO | LBI–LBO |

Each rail follows the original Bézier curves. Divide the upper and lower
spans separately into eight equal arc lengths, then connect corresponding
samples with straight rows three quads wide. Each side has 48 quads and
shares its temple row between the two spans.

Two bands continue around the outer oval. The third bends around each
eye at two shared six-way poles, shown in red. The forehead pole is
the ridge sample nearest 20% of the rise from the inner brow to the
outer rim. The nose pole is nearest 17% of the drop from the mean
junction height to **NO**. Four edges connect them along the ridge.
Each half adds four rows across the forehead, five around the nose
and four quads along the bridge, bringing the total to 158 quads.

Gray curves across the forehead and bridge are references. There is
no smoothing or rim rounding. When the side anchors are available but
the nose anchors are missing, **Next** skips trimming and shows the
two open strips. Drag to rotate and pinch to zoom.

## Verification

Run the component tests with `--filter FullyQualifiedName~FaceMaskTest`.
They exercise the distance boundaries, routed taps, interrupted bursts,
registration of a synthetic asymmetric face, landmark placement, cheek
and brow tangents, vertical temple handles, eye loop closure and tangents,
free cubic geometry, gaps in the projected outline, perpendicular pad
guides, slider travel, shared temple rows, rotation and zoom. At nine
slider combinations check the two poles, winding and three boundary loops.
Inspect the synthetic `MaskTopology.png` and `MaskTempleSide.png` among the
`Mask*.png` and `Mask*.svg` files in the test output folder.
The optional local replay reads `XUI_PRIVATE_FACE_MODEL`
without writing any scan data. Live pose direction and tracking stability
still require a physical TrueDepth session.
