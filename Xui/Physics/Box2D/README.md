# Xui.Physics.Box2D

Managed C# port in progress of Erin Catto’s native Box2D v3.2.0. The first slice provides circle containment, mass, finite ray casts, and local contact manifolds for a circle against another circle or a capsule. A positive manifold separation represents a speculative contact. This slice uses the upstream default of one length unit per metre.

```csharp
using System.Numerics;
using Xui.Physics.Box2D;

var target = new Circle(new Vector2(5, 0), 1);
var hit = target.CastRay(new Ray(Vector2.Zero, new Vector2(10, 0)));
// hit.Fraction == 0.4f, hit.Point == (4, 0), hit.Normal == (-1, 0)
```

Open **Archer Range** in DemoApp. Use the bottom-right button to cycle through Orchard, Workshop, Siege Tower, Sleeping Quarry, Switchyard, Bank Shot, Needle Gate, Cart Run, Signal Works and Parcel Relay. In Siege Tower, aim low at the bottom crate and release to send a stone through the stack. In Sleeping Quarry, displace the three marked blocks while keeping the slate in both side pockets still for four seconds after launch.

In **Cart Run**, shoot the green signal to start the delivery. Motor torque reaches the ground through two tires. The wheels ride over raised sections on independent sprung axles while the chassis crosses three flags. Use `World.AddWheel` with a world-space anchor and suspension axis, frequency in Hz, damping ratio, maximum torque in N·m and optional travel stops in metres. Set `MotorSpeed` in radians per second.

AddBox and AddPolygon create static scenery (zero mass) or dynamic rigid bodies. AddCircle takes a centre, radius and mass. AddCapsule takes two world-space cap centres, a radius and mass. Set Body.Restitution to control rebound; the larger coefficient in a pair applies to impacts approaching faster than 1 m/s. AddPivot connects two anchors, and AddSpring suspends one body from another. World.Step defaults to one push iteration per fixed step, as in the pinned native solver. Pass an explicit iteration count for additional solves. Enable World.EnableRestitutionPropagation to include supporting contacts in restitution. Advance World.Step at a fixed timestep, then use World.Touching to check contacts that overlap or carry a normal impulse.

The game uses the scalar contact and joint equations adapted from native Box2D v3.2.0. World.Step uses the managed dynamic AABB tree to find candidate body pairs, then tests their shapes for contact. The new assembly shares the polygon body representation with Box2DLite at compile time. Its runtime dependencies exclude both Box2DLite and the native library. See the [port checklist and native fixture instructions](TODO.md), [pinned upstream source notices](../../../NOTICES-Box2D.md), [native MIT license](LICENSE), and [Box2D-Lite source notices](../../../NOTICES-Box2DLite.md).

Set the category, mask and signed group through `Body.Filter`. After each step, read `World.BeginContacts` and `World.EndContacts` for newly created and ended manifold pairs, including speculative contacts. Consume these spans before the next step.

In Switchyard, shoot through the numbered signals in order to raise their gates. Each signal starts a force-limited prismatic motor. The last gate traps a crate against an overhead beam, leaving just enough clearance. Create a sensor with the shape factory’s `isSensor: true` overload and set `EnableSensorEvents` on both participants. After stepping, read `SensorBeginEvents`, `SensorEndEvents` and `SensorOverlaps` before advancing again. Each record identifies its sensor and visitor. Sensors sample the final pose and apply no collision impulse. For a thin trigger, also set `EnableSensorSweeps` on the sensor and leave `World.EnableContinuous` enabled. Read `World.SensorCrossings` after the step. Each crossing identifies the sensor, visitor, fraction of the full step, and whether the visitor entered or left. A single tick can contain both transitions while final occupancy is empty. This stream follows motion during integration, including early stops. Use the existing overlap events for spawning, removal, filter changes and shapes rotating during the step. Needle Gate uses a thin scanner to register stones that pass through the opening.

Call `World.RemoveBody(body)` to retire a body, its tree proxy, and its attached pivots and springs. It returns false for a foreign or already removed body. Live contact queries update immediately. Read destruction end events after the next step. Their body references still identify the removed participants.

In Bank Shot, aim up at the ceiling rail and follow the reflected line to a target. Only a stone that touches the rail can score. The flat-face guide casts against fixed boxes expanded by the stone radius. The simulation determines the bounce and score. Corner grazes can differ from the guide.

`DynamicTree.CastRay` returns the nearest box entry and its proxy ID, with an optional category mask and a shape callback for precise intersections. A miss returns ID -1. The visit count measures traversal work. `Rebuild()` repartitions every live proxy and preserves its ID.

In Needle Gate, the thin line previews a point and the red disk marks where the full stone would touch the gate. Adjust the angle to clear the lip. The targets score on simulated contact.

`ConvexQuery.Distance` returns the surface separation, two witness points and the normal from A toward B. Supply convex core vertices in a common coordinate frame and a radius for each proxy. `ConvexQuery.Cast` holds A fixed and translates B up to the requested fraction. Its contact point is on A for an ordinary hit. An initial overlap returns fraction zero and a zero normal. Neither query allocates during the solve.

`World.EnableContinuous` defaults to true. A solid travelling more than half its minimum extent in one step sweeps its translation against filtered static solids. Circles may spin freely. Turning polygons and capsules sweep their tips as well as their centres. In **Signal Works**, choose the direction for the first two arms. The third starts against its red stop. A long clockwise turn brings the opposite tip back into the pin during the same tick. A quarter turn finishes upright. `Body.MotionFraction` reports the permitted fraction of the latest displacement. The regular contact solver handles the impact on the next step. In Needle Gate the dots beyond a clipped stone show where the rest of that tick would have taken it.

Sleeping Quarry enables `World.EnableSleep`. Dynamic bodies connected by contacts, springs and pivots sleep together after half a second below the 0.05 m/s threshold. Static supports keep the piles independent. `Body.Wake()`, velocity or pose edits, gravity changes and contact changes can wake bodies. Connectivity propagates the wake on the next step. Inspect `Body.IsAwake` or `World.AwakeBodyCount`. The two HUD counts are sleeping slate blocks, and amber marks awake slate.

In **Parcel Relay**, choose when to dispatch a parcel so it meets the courier at the crossing. Set `Body.IsBullet = true` on the parcel to sweep it against non-bullet dynamic solids while `World.EnableContinuous` is enabled. Both bodies advance to the same impact time. Either body can turn while travelling. The final swing dock carries its parcel on a rotating arm. Dispatch early enough for its tip to meet the courier. Boxes, convex polygons, capsules and circles support the sweep. Pairs of two bullets still use discrete solid collision.

In **Cart Run**, shoot the green signal to open the barrier, start the wheel motors and reel in the suspended crate. The kinematic trolley travels once the cable is short. Select **Show physics** to see the collision cores, joint anchors and contact normals while playing. Supply an `IPhysicsDebugDraw` implementation to `World.Draw` to inspect these layers from another renderer. Shape vertices and radii are in metres.

Use `AddRoundedHull` with unordered points, skin radius and density to construct a rounded polygon. Use `AddWeld` to join two bodies at a world-space anchor. Linear and angular frequencies can be configured independently. Zero hertz locks the corresponding motion.

Use `AddCompound` and `AttachShape` to build one rigid body with multiple local shapes. Removing a shape updates the center of mass and inertia and preserves joint anchor positions. A sensor fixture can use zero density. In Cart Run the scanner releases the red bumper at the checkpoint.

Use `StepFrame(seconds, substeps)` for several constraint steps per collision update. The existing `Step(seconds, iterations)` continues to run one integration step. Use `World.Fork(out var handles)` between frames to capture an independently playable world. Resolve bodies, joints and shape handles through the returned map. Siege Tower's **Rewind shot** restores its pre-launch world and ammunition.
