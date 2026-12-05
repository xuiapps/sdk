# Your first GPU triangle

Build a colored triangle that sits inside an ordinary Xui view. You will create its shaders once, submit three vertices, and let the runtime retain the resulting surface between changes.

This example needs `Xui.Core` and the `Xui.CompileTime` analyzer. DemoApp already includes both. The analyzer generates shader source and entry-point helpers from `[ShaderProgram]`; copying the file into a project without that analyzer leaves those helpers undefined. Android additionally needs the shader asset build targets used by DemoApp to compile generated shader source to SPIR-V.

## Draw the triangle

[GPU triangle](../../../../../Apps/DemoApp/Docs/Gpu/Triangle.cs#GpuTriangle)

The SVG shows the example's **unavailable-renderer fallback**. Start the demo to request a real WebGL 2 surface. On a browser that permits WebGL 2, the rectangle becomes a triangle with interpolated purple, pink, and blue corners. If GPU presentation is unavailable, the fallback stays visible.

## Follow one frame

`RenderCore` supplies a stable `Key`, the view's `Frame`, and whether scene data changed. The runtime creates or resizes a target and calls `IGpuSurfaceContent.Render`. The callback creates shaders and a command list on first use, then begins a pass, binds the pipeline, uploads vertices and a transform, draws, ends, and commits.

The vertices already occupy clip space. The identity matrix keeps their coordinates unchanged. Depth and culling are disabled so a first triangle does not disappear because of an accidental winding convention. The fragment shader returns the interpolated vertex color.

`HasUpdates = false` lets the runtime reuse the previous frame. It still draws again when a target is new or resized. If you change a vertex or uniform later, set the dirty flag and call `InvalidateRender()`.

## Keep ownership explicit

The callback borrows `target`; the view does not dispose it. `OnDeactivate` releases only the resources the view created and resets the dirty state for reactivation. Shader compilation errors remain visible exceptions rather than being swallowed as a missing capability.

To run locally from a checkout:

```sh
dotnet run --project Xui/Apps/DemoApp/DemoApp.Desktop.csproj -- --demo gpu/triangle
```

Continue with [C# shaders](../shaders/index.md) to understand the stage contracts.
