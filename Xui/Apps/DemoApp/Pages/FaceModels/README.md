# Face model capture

In DemoApp on a TrueDepth iPhone, open **Device Info → Face model capture**.
Choose **Capture model**. Keep your head still and move the phone around your face.
The gray oval marks the target. The cyan oval grows as the phone
comes closer. Tap anywhere on the guide when both ovals turn green.
Hold still while the app takes five distinct depth frames. If tracking drops,
the pose leaves the target or the depth stream stalls, the counter pauses.
Follow the guide to resume automatically from the same count.

| Phone position | Horizontal angle | Elevation |
| --- | --- | --- |
| Front | 0° | 10° above |
| Right | 30° right | 10–15° below |
| Left | 30° left | 10–15° below |

For the right view, turn the phone a quarter turn so the front camera is on
the right edge. For the left view, put the camera on the left edge. The
30° position in the table describes where to hold the camera relative to
your face. The guide follows the forehead in the preview, so raising or
lowering a sideways phone moves the oval across the screen. The page and
camera feed keep their original orientation.

The target distance is 20 cm from the eye midpoint, with 2.5 cm tolerance.
Yaw tolerance is 5°. Front elevation tolerance is 4°. The eye midpoint must
start within 13% of the preview width and height from its center.
After the tap, the app allows 4 cm of distance variation from the target,
9° of yaw error, 7.5° of front or 6° of side elevation error and 20% framing
offset to accommodate hand movement.

The live camera draws a sparse white overlay across the sensor, including
ears and background surfaces. The 20 cm target guides phone positioning only.
Each stored frame retains every valid depth pixel at the delivered sensor
resolution. Review fits the measured camera rays into the viewer so you can
inspect the edges of each side capture, even on previously saved models.
Areas the camera could not measure remain gaps.

## Moving a private fixture to the Mac

Choose **Save model** to write a new file to the app's local library, which
is excluded from backup. **Load model** lists the files and offers confirmed
deletion. **Export to Files** opens the system picker to copy a saved model.
A copy outside the app is independent of the local library. Treat it as
sensitive biometric data. Keep it outside the repository and shared folders.

The desktop test project uses the same loader as iOS. To replay a specific
file in memory from the repository root, run

```sh
XUI_PRIVATE_FACE_MODEL="$HOME/Private/face.xuiface" \
  dotnet test Xui/Tests/Component/Xui.Tests.Component.csproj \
  --filter FullyQualifiedName~FaceModelTest.ReplayModelFramesInMemory
```

With the variable unset, this test uses synthetic samples. It passes each
frame through `FaceFrameView` and `SVGDocument.ToSVG()` in memory. An SVG
contains embedded point colors. Keep real renders private. The separate
guide and library snapshot tests always use synthetic inputs.

## .xuiface version 1

Numbers are little-endian. Counts, dimensions and indices are signed 32-bit
integers. The file starts with the eight bytes `XUIFACE\0`, version 1,
creation time in Unix milliseconds (signed 64-bit), view count 3, then
frames per view 5. Frame order is front, right, left in the preview. The
raw yaw targets remain 0°, −30°, +30° in the original eye-relative coordinates.
Each frame contains

1. ARKit frame and depth timestamps in seconds, two 64-bit floating-point values.
2. Camera-to-world then head-to-world transforms, each 16 row-major 32-bit
   floats in System.Numerics row-vector convention. Translations are meters.
3. Left and right eye centers in head coordinates, each three 32-bit floats
   in millimeters. `FaceFrame.CameraMm` gives the camera in the same space.
4. Depth width, height and valid sample count.
5. One 20-byte record for each valid sample in ascending sensor order.
   Each record holds the original pixel index `y * width + x`, head-local
   XYZ in millimeters as three 32-bit floats, then a 32-bit camera color
   `0xAARRGGBB` sampled from this frame. Alpha is 255 for measured color.
   Zero means color unavailable. Missing pixel indices are depth gaps.

Coordinates use calibrated, distortion-corrected deprojection. Color comes
from the matching camera image after YCbCr conversion. Files contain no
weights, fitted geometry, merged frames or full-resolution color images.
The loader rejects unknown versions. Extend the reader before changing the
version written by the app.
