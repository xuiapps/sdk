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
  From the junction, follow the measured surface toward the near edge of
  the assumed 24 mm eye circle, shown in white on the face. Each pad
  starts at half of that surface distance, lowered 5 mm and resampled
  on the skin. Measure the shortest 3D distance from each pad point to
  the corresponding purple eye loop. The two distances must match.
  Search between 1/3 and 2/3 of each trace for a shared distance close
  to the average of the two halfway measurements. If the ranges do not
  overlap, shorten the longer offset toward its closest purple point.
  This can lift the guide off the skin until the fitting step. If either
  trace is missing, omit both pads. The landmark screen shows both
  distances in mm. Zoom to 2× for guide names and 3× for handles.
- Small dots show the Bézier handles. Each matches its anchor color and
  connects to it with a thin gray line. The yellow handles extend sideways
  at the ridge anchor's height and depth. Each **NI** handle measures
  one-sixth of the **RBI**–**LBI** span. Each **NO** handle measures
  one-fifth of the **RBO**–**LBO** span. If one cheek is missing, the remaining
  side uses the horizontal span between the eye columns. Pinch to inspect
  the handles. The scan does not measure tissue stiffness or pressure.

## From curves to a contact surface

Tap **Next** to see only the outer oval, both eye openings and the white
eye outlines on the scan. Both sliders start at 50%. The bridge slider
blends the purple brow return toward red. The pad slider blends the
junction-to-cheek section toward green, leaving the rest unchanged.
Each original cubic is split to match the guide's two spans. Blending
their corresponding handles keeps the joins tangent throughout the range.
At 0% the purple shape is unchanged. At 100% the opening follows the guide.

Tap **Next** to inspect **Raw topology**. Drag to rotate and pinch
to zoom. The viewer shows all visible triangle edges and the number
of triangles. The 2.4 mm grid wraps around the temples. Shared edges
are clipped at all three boundaries. Interior vertices relax along their
tangent planes and project back to the scan. The fitted sheet estimates
missing depths from adjacent vertices, leaving the measured scan intact.
The viewer reports the fraction of vertices that required interpolation.

Tap **Next** for **Mesh smoothing**. The slider starts at 50%. Moving it
recalculates the vertices from the original fitted mesh. Zero restores
the exact raw positions and 100% runs six smoothing passes. Each rim
uses its own two neighbors to keep the surface from shrinking into the
eye openings. Use **Raw topology** to compare the original polygons.

Tap **Next** again to subdivide each triangle twice and round the rims
on a copy of the smoothed surface. **Edit smoothing** restores the
previous setting without accumulating the rim offsets.

The outer roll spans 5 mm, narrowing to 2 mm at **NO**. Each eye roll
spans 3 mm and narrows to 2 mm at the nose. In cross-section a quadratic
Bézier leaves the skin tangentially at the inset, uses the original edge
as its control and ends half the inset width outward along the normal.
This is an open contact surface for inspection, with no solid backing.

## Verification

Run the component tests with `--filter FullyQualifiedName~FaceMaskTest`.
They exercise the distance boundaries, routed taps, interrupted bursts,
registration of a synthetic asymmetric face, landmark placement, cheek
and brow tangents, vertical temple handles, eye loop closure and tangents,
free cubic geometry, gaps in the projected outline, pad balance,
slider endpoints, three closed boundary loops, rotation and zoom.
The synthetic forehead gap has a 0.5 mm maximum depth error check
at 0%, 50% and 100% trim. Inspect the synthetic
`Mask*.png` and `Mask*.svg` files in the test output folder.
The optional local replay reads `XUI_PRIVATE_FACE_MODEL`
without writing any scan data. Live pose direction and tracking stability
still require a physical TrueDepth session.
