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

**NI** and **NO** mark the inner and outer nose anchors. **LP** and **RP**
mark the pad turns. **LG** and **RG** mark the green bridge joins.
At 2× zoom, smaller handles get their anchor's name and a number, such as
**NI1**. Labels move to avoid nearby points and text as the face rotates.

- Blue points mark the brow, forehead and cheeks. Each green temple point
  starts at the first outward crossing of the eye-height section at a
  straight-line distance of 35 mm (inner) or 55 mm (outer) from its eye.
  Each pair then shares its mean Z. The mesh supplies X independently on
  each side at that depth, so final distances can differ on asymmetric faces.
- The temple handles share a tangent to the constant-Z section. A local
  line fit through the anchor uses samples up to 4 mm above and below it.
  Each handle extends along that line by two-thirds of the vertical gap
  to the corresponding brow or cheek.
- Yellow points sit 10% and 60% along the measured root-to-tip ridge.
  When there is no distinct dip, the ridge nearest the eye midpoint
  supplies the root. A gap elsewhere on the ridge does not discard an
  anchor that has its own measured support.
- The purple inner and teal outer Bézier curves span the forehead directly
  between the two brow landmarks. Horizontal cheek handles round the
  underside. Only the curves get extra smoothing.
- Small dots show the Bézier handles. Each matches its anchor color and
  connects to it with a thin gray line. The yellow handles extend sideways
  at the ridge anchor's height and depth, 12 mm each way on the lower
  outline and 3.8 mm on the upper pad. The curves leave the ridge
  horizontally and blend back onto the measured face. Pinch to inspect
  the handles and rotate to check their alignment in profile.
- The purple nose pad crosses the upper yellow point. Opposing handles
  share a tangent where each side turns down toward the cheek. Each short
  green bridge curve ends on the pad about 6.5 mm from the ridge, with one
  green handle at the join. The teal outline runs directly from the lower
  yellow point to each cheek in a single span. Unsupported areas can
  interrupt the curves. The scan does not measure tissue stiffness or pressure.

## Verification

Run the component tests with `--filter FullyQualifiedName~FaceMaskTest`.
They exercise the distance boundaries, routed taps, interrupted bursts,
registration of a synthetic asymmetric face, landmark placement, pad
tangents, bridge joins, rotation and zoom. Inspect the synthetic
`Mask*.png` and `Mask*.svg` files in the test output folder.
The optional local replay reads `XUI_PRIVATE_FACE_MODEL`
without writing any scan data. Live pose direction and tracking stability
still require a physical TrueDepth session.
