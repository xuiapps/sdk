# Modern Box2D source notices

Xui.Physics.Box2D contains managed C# translations and adaptations of Box2D v3.2.0 by Erin Catto. The links identify the exact upstream revision used. Individual source files retain their SPDX copyright attributions. The [upstream MIT license](https://github.com/erincatto/box2d/blob/178495ba35695aefe9c321e569d2277f06db3b90/LICENSE) is reproduced in [Xui/Physics/Box2D/LICENSE](Xui/Physics/Box2D/LICENSE). Both the license and this notice are embedded in the managed assembly.

| Managed implementation | Original source |
| --- | --- |
| Sleep.cs | [src/solver.c](https://github.com/erincatto/box2d/blob/178495ba35695aefe9c321e569d2277f06db3b90/src/solver.c), [src/island.c](https://github.com/erincatto/box2d/blob/178495ba35695aefe9c321e569d2277f06db3b90/src/island.c) |
| ContinuousCollision.cs | [src/solver.c](https://github.com/erincatto/box2d/blob/178495ba35695aefe9c321e569d2277f06db3b90/src/solver.c) |
| MovingSweep.cs (bullet eligibility and relative cast) | [src/solver.c](https://github.com/erincatto/box2d/blob/178495ba35695aefe9c321e569d2277f06db3b90/src/solver.c) and [src/distance.c](https://github.com/erincatto/box2d/blob/178495ba35695aefe9c321e569d2277f06db3b90/src/distance.c) |
| ConvexQuery.cs, RotatingSweep.cs (GJK and impact tolerance) | [src/distance.c](https://github.com/erincatto/box2d/blob/178495ba35695aefe9c321e569d2277f06db3b90/src/distance.c) |
| Sensors.cs | [src/sensor.c](https://github.com/erincatto/box2d/blob/178495ba35695aefe9c321e569d2277f06db3b90/src/sensor.c) |
| BroadPhase.cs | [src/broad_phase.c](https://github.com/erincatto/box2d/blob/178495ba35695aefe9c321e569d2277f06db3b90/src/broad_phase.c) |
| CollisionFilter.cs | [src/shape.h](https://github.com/erincatto/box2d/blob/178495ba35695aefe9c321e569d2277f06db3b90/src/shape.h), [src/types.c](https://github.com/erincatto/box2d/blob/178495ba35695aefe9c321e569d2277f06db3b90/src/types.c) |
| DynamicTree.cs and TreeRays.cs | [src/dynamic_tree.c](https://github.com/erincatto/box2d/blob/178495ba35695aefe9c321e569d2277f06db3b90/src/dynamic_tree.c), [include/box2d/collision.h](https://github.com/erincatto/box2d/blob/178495ba35695aefe9c321e569d2277f06db3b90/include/box2d/collision.h) |
| DebugDraw.cs, ContactWorkers.cs, WorldEvents.cs, SolverSettings.cs | [src/solver.c](https://github.com/erincatto/box2d/blob/178495ba35695aefe9c321e569d2277f06db3b90/src/solver.c), [src/physics_world.c](https://github.com/erincatto/box2d/blob/178495ba35695aefe9c321e569d2277f06db3b90/src/physics_world.c) |
| CharacterMover.cs | [src/mover.c](https://github.com/erincatto/box2d/blob/178495ba35695aefe9c321e569d2277f06db3b90/src/mover.c) |
| JointLifetime.cs | [src/joint.c](https://github.com/erincatto/box2d/blob/178495ba35695aefe9c321e569d2277f06db3b90/src/joint.c) |
| WideContacts.cs | [src/contact_solver_wide.inl](https://github.com/erincatto/box2d/blob/178495ba35695aefe9c321e569d2277f06db3b90/src/contact_solver_wide.inl) |
| JointGraph.cs and ContactGraph.cs | [src/constraint_graph.c](https://github.com/erincatto/box2d/blob/178495ba35695aefe9c321e569d2277f06db3b90/src/constraint_graph.c), [src/constraint_graph.h](https://github.com/erincatto/box2d/blob/178495ba35695aefe9c321e569d2277f06db3b90/src/constraint_graph.h), [include/box2d/constants.h](https://github.com/erincatto/box2d/blob/178495ba35695aefe9c321e569d2277f06db3b90/include/box2d/constants.h) |
| BodyId.cs | [include/box2d/id.h](https://github.com/erincatto/box2d/blob/178495ba35695aefe9c321e569d2277f06db3b90/include/box2d/id.h), [src/body.c](https://github.com/erincatto/box2d/blob/178495ba35695aefe9c321e569d2277f06db3b90/src/body.c) |
| World.cs, CompoundBody.cs, Kinematics.cs and BodyForces.cs | [src/body.c](https://github.com/erincatto/box2d/blob/178495ba35695aefe9c321e569d2277f06db3b90/src/body.c), [src/contact_solver.c](https://github.com/erincatto/box2d/blob/178495ba35695aefe9c321e569d2277f06db3b90/src/contact_solver.c), [src/solver.c](https://github.com/erincatto/box2d/blob/178495ba35695aefe9c321e569d2277f06db3b90/src/solver.c) |
| Softness.cs | [src/solver.h](https://github.com/erincatto/box2d/blob/178495ba35695aefe9c321e569d2277f06db3b90/src/solver.h) |
| Circle.cs, ShapeMass.cs and RoundBody.cs | [src/geometry.c](https://github.com/erincatto/box2d/blob/178495ba35695aefe9c321e569d2277f06db3b90/src/geometry.c), [include/box2d/math_functions.h](https://github.com/erincatto/box2d/blob/178495ba35695aefe9c321e569d2277f06db3b90/include/box2d/math_functions.h) |
| ConvexHull.cs | [src/hull.c](https://github.com/erincatto/box2d/blob/178495ba35695aefe9c321e569d2277f06db3b90/src/hull.c) |
| WorldQueries.cs | [src/physics_world.c](https://github.com/erincatto/box2d/blob/178495ba35695aefe9c321e569d2277f06db3b90/src/physics_world.c), [src/geometry.c](https://github.com/erincatto/box2d/blob/178495ba35695aefe9c321e569d2277f06db3b90/src/geometry.c) |
| ChainManifold.cs, ChainSegment.cs, Contacts.cs and PolygonContacts.cs | [src/contact.c](https://github.com/erincatto/box2d/blob/178495ba35695aefe9c321e569d2277f06db3b90/src/contact.c), [src/manifold.c](https://github.com/erincatto/box2d/blob/178495ba35695aefe9c321e569d2277f06db3b90/src/manifold.c), [include/box2d/collision.h](https://github.com/erincatto/box2d/blob/178495ba35695aefe9c321e569d2277f06db3b90/include/box2d/collision.h) |
| RevoluteJoint.cs | [src/revolute_joint.c](https://github.com/erincatto/box2d/blob/178495ba35695aefe9c321e569d2277f06db3b90/src/revolute_joint.c) |
| PrismaticJoint.cs | [src/prismatic_joint.c](https://github.com/erincatto/box2d/blob/178495ba35695aefe9c321e569d2277f06db3b90/src/prismatic_joint.c) |
| WeldJoint.cs | [src/weld_joint.c](https://github.com/erincatto/box2d/blob/178495ba35695aefe9c321e569d2277f06db3b90/src/weld_joint.c) |
| WheelJoint.cs | [src/wheel_joint.c](https://github.com/erincatto/box2d/blob/178495ba35695aefe9c321e569d2277f06db3b90/src/wheel_joint.c) |
| DistanceJoint.cs | [src/distance_joint.c](https://github.com/erincatto/box2d/blob/178495ba35695aefe9c321e569d2277f06db3b90/src/distance_joint.c) |

The [Box2D-Lite notice](NOTICES-Box2DLite.md) covers the shared polygon body representation separately.
