# Transforms and coordinate spaces

Draw a dial with twelve marks and a hand that rotates one step per press. The geometry stays simple because each part is drawn near its own origin.

A drawing transform changes where later commands land. It does not change `Frame`, rearrange siblings, or automatically move a view's interaction region.

[Translate, scale, and rotate a dial](../../../../../Apps/DemoApp/Docs/Canvas/Transforms/TransformDial.cs#TransformDial)

## Establish a useful origin

Translate to `Frame.Center` first. The hand can now be a rectangle around `(0, 0)` rather than a collection of window coordinates. Scale uniformly so a 320-unit design fits the available frame.

Each mark saves the current state, rotates by its angle, draws a small rectangle above the origin, and restores. Without that inner restore, each iteration would add its rotation to all previous rotations.

Angles use radians. Twelve equally spaced marks are separated by `NFloat.Pi / 6`. With the usual downward screen Y axis, positive rotation moves clockwise.

## Understand composition order

`Translate`, `Scale`, and `Rotate` multiply the current transform. Their order changes the result. Translating to the center and then rotating makes the hand turn around that center. Rotating before applying a translation rotates the translation vector too.

With `AffineTransform`, `left * right` applies `right` first. For example, `Translate(offset) * Scale(factors)` scales local geometry, then moves it. The same matrix can transform a `Point`; transforming a `Vector` ignores translation, which is appropriate for a movement delta or direction.

Prefer `Transform(matrix)` when adding to an inherited context transform. `SetTransform(matrix)` replaces it; using that inside a child can discard a parent scroll or zoom transform.

## Convert input using the inverse

If `screen = transform * world`, then `world = transform.Inverse * screen`. Subtract any frame-relative origin that you introduced separately before applying the inverse. Keep those steps consistent with the render path.

A zero scale creates a singular transform. Clamp zoom to a positive range and reject invalid values before using an inverse. Also distinguish points from deltas: adding a translation to a drag delta makes the object jump.

The dial reacts anywhere within its untransformed frame, so it does not need geometry hit testing. For a transformed child view, use [Transforms, clipping, and layers](../../views/transforms-layers/index.md). For individual objects inside a canvas, [Build an interactive drawing surface](../drawing-surface/index.md) uses the same camera calculation for both drawing and selection.

Try moving the origin to the upper-left corner while keeping the rotation. The new pivot makes the multiplication order visible immediately.
