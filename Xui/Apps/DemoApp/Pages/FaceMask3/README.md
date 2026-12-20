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

Each tap collects five distinct depth frames. A gap in delivery, lost
tracking or a move outside the allowed pose pauses the count. The camera
stops after the third burst. Processing runs locally in memory. This example
does not save frames or modify the separate Face model capture library.

Each burst is registered and fused independently. The two fused side
surfaces are matched to the center on the rigid upper face. Those transforms
are applied to the original frames for a final robust fusion. Drag to rotate
the result and pinch to zoom.

- Blue points mark the brow, forehead and cheeks. Green points follow the
  eye-height section back around the temples.
- Yellow points sit 10% and 60% along the measured root-to-tip ridge.
- The pink inner and teal outer splines interpolate the landmarks in the
  surface chart. Unsupported areas can interrupt the curves.

## Verification

Run the component tests with `--filter FullyQualifiedName~FaceMaskTest`.
They exercise the distance boundaries, routed taps, interrupted bursts,
registration of a synthetic asymmetric face, landmark placement, rotation
and zoom. Inspect the synthetic `Mask*.png` and `Mask*.svg` files in the
test output folder. The optional local replay reads `XUI_PRIVATE_FACE_MODEL`
without writing any scan data. Live pose direction and tracking stability
still require a physical TrueDepth session.
