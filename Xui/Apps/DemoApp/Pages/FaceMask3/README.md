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

- Blue points mark the brow, forehead and cheeks. Green points follow the
  eye-height section back around the temples.
- Yellow points sit 10% and 60% along the measured root-to-tip ridge.
  When there is no distinct dip, the ridge nearest the eye midpoint
  supplies the root. A gap elsewhere on the ridge does not discard an
  anchor that has its own measured support.
- The purple inner and teal outer Bézier curves span the forehead directly
  between the two brow landmarks. Horizontal cheek handles and vertical
  temple handles round the sides. Only the curves get extra smoothing.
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
