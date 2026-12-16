# Xui.Physics.Box2DLite

Managed port of the rigid-body box collider, sequential impulse contact solver and point-to-point joint from [Erin Catto’s Box2D-Lite](https://github.com/erincatto/box2d-lite). The assembly embeds the upstream MIT license and the original C++ source notices. [Source attribution](../../../NOTICES-Box2DLite.md) · [MIT license](LICENSE) This library has no Xui rendering or native runtime dependency.

Use metres, kilograms and radians. Call World.Step with a fixed positive timestep. The world caches clipped contact impulses between steps and reuses the contact buffer, broad-phase ordering and dictionaries. Adding bodies or reaching a new contact high-water mark can grow those buffers. A world owns its bodies for its lifetime.

AddPivot creates a hinge at a world-space anchor. AddSpring attaches a damped axial spring between two body centres. AddPolygon accepts 3–32 strictly convex counterclockwise vertices and computes the centre of mass and inertia for uniform density.

Collisions use discrete oriented boxes and convex polygons. Pick a substep that keeps the fastest body's displacement smaller than the thinnest obstacle. Modern Box2D features such as time-of-impact CCD, sleeping, circle fixtures, and SIMD contact batches are outside this implementation.
