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
  connects to it with a thin gray line. Handles are defined in the unwrapped
  surface chart. Outside measured coverage, only the handle guide uses
  the anchor depth. Pinch to inspect the closely spaced nose handles.
- The continuous purple nose pad crosses the upper yellow point, turns
  down each side of the nose and rounds into the cheeks. The short green
  bridge ends on the pad 6 mm either side of the upper point. The teal
  outline passes independently through the lower yellow point and rises
  2.5 mm beside the lower anchor to clear more of the tip. These are
  preview offsets. The scan does not measure tissue stiffness or pressure.
  Unsupported areas can interrupt the curves.

## Verification

Run the component tests with `--filter FullyQualifiedName~FaceMaskTest`.
They exercise the distance boundaries, routed taps, interrupted bursts,
registration of a synthetic asymmetric face, landmark placement, rotation
and zoom. Inspect the synthetic `Mask*.png` and `Mask*.svg` files in the
test output folder. The optional local replay reads `XUI_PRIVATE_FACE_MODEL`
without writing any scan data. Live pose direction and tracking stability
still require a physical TrueDepth session.
