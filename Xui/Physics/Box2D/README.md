# Xui.Physics.Box2D

Managed C# port in progress of Erin Catto’s native Box2D v3.2.0. The first slice provides circle containment, mass, finite ray casts, and local contact manifolds for a circle against another circle or a capsule. A positive manifold separation represents a speculative contact. This slice uses the upstream default of one length unit per metre.

```csharp
using System.Numerics;
using Xui.Physics.Box2D;

var target = new Circle(new Vector2(5, 0), 1);
var hit = target.CastRay(new Ray(Vector2.Zero, new Vector2(10, 0)));
// hit.Fraction == 0.4f, hit.Point == (4, 0), hit.Normal == (-1, 0)
```

World stepping is scheduled for iteration 2. The existing Archer Range game runs on [Xui.Physics.Box2DLite](../Box2DLite/README.md). See the [port checklist and native fixture instructions](TODO.md) and [upstream MIT license](LICENSE).
