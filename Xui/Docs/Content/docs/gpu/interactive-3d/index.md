# Build an interactive 3D view

Make a 3D object feel attached to the pointer while it moves, then let it settle after release. DemoApp's cube separates this interaction from the hardware renderer: `CubeSurface` owns rotation and gestures; `GpuHardwareCubeTestView` owns GPU submission.

Run DemoApp and open **3D Rendering** (desktop) or **GPU > 3D** (phone). Drag horizontally to turn the cube, vertically to tilt it, and release. A new press stops its current coast so the next drag responds immediately.

## Keep input in logical coordinates

Track one active pointer ID. On press, record the position and request drag capture. On movement, subtract the previous position and convert that logical distance into pitch and yaw. Clamp pitch so the object cannot flip past the useful inspection range. Allow yaw to continue across revolutions.

Handle `Cancel` and `LostCapture` as terminal paths. Clear the active pointer and stop pending motion. A release-only cleanup path leaves a cube stuck dragging when another gesture wins or the window loses the contact.

## Sample motion with the frame clock

Pointer events arrive at different rates on different platforms. The cube samples rotation changes during `AnimateCore`, computes angular velocity from elapsed seconds, and applies an exponential decay after release. It requests more frames while motion remains active and invalidates scene rendering only when rotation changes.

This keeps a quick mouse flick and a touch drag on the same timing model. Avoid assuming that every input event represents one display frame.

## Retain presentation, release ownership

A scene version tells the native GPU surface whether another submission is needed. Navigation can move the retained surface without redrawing the mesh. The hardware callback uses the target's actual aspect ratio and never retains the borrowed target.

The complete renderer below depends on DemoApp's sibling `CubeSurface`, `CubeMesh`, and `CubeShader` sources; run it in the repository rather than copying this one file alone.

[Hardware cube renderer](../../../../../Apps/DemoApp/Pages/ThreeD/Tests/GpuHardwareCubeTest/GpuHardwareCubeTest.cs)

When the page deactivates, stop animation, release captures, and dispose its command list, shaders, and owned offscreen target. Android lacks the offscreen readback path, so native presentation and fallback capture are separate capabilities. The [triangle](../triangle/index.md) is the smaller self-contained starting point before adopting this larger interaction.
