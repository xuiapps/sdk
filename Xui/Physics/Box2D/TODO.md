# Managed Box2D port

Upstream is native Box2D **v3.2.0**, commit **178495ba35695aefe9c321e569d2277f06db3b90**. Source paths below refer to that revision. Port and test against this pin until an explicit upstream update. [Pinned source](https://github.com/erincatto/box2d/tree/178495ba35695aefe9c321e569d2277f06db3b90)

The new assembly uses single-precision metres and value types. Both Archer Range levels use this assembly. The independent Box2DLite assembly remains available to other callers. During early iterations, compare the same inputs against native reference outputs before adopting a new subsystem. Mark a slice complete when the implementation, tests, and upstream references land together.

## First playable milestones

| State | Iteration and upstream scope | Observable result and acceptance check |
| --- | --- | --- |
| [x] | **1. Circle queries and contacts.** Circle point test, mass and ray cast from geometry.c. Circle–circle and capsule–circle local manifolds from manifold.c, plus their normalization and transform helpers. | Cast a finite ray or inspect the normal, point and signed separation for a shape pair. Compare touches, initial overlaps, degenerate rays, speculative contacts, misses and rotated offsets against the pinned C build. |
| [x] | **2. Drop, bounce and rest.** World stepping accepts circle and capsule bodies, rounded contacts and restitution. | Compare the ball’s height and vertical velocity on every step of a three-second drop onto a capsule. Check mixed polygon/round contacts and resting stability. |
| Partial | **3. Stack and topple crates.** The range uses two-point polygon face clipping, stable vertex-pair IDs, speculative face contacts, and shared Xui polygon mass/geometry. | Workshop exercises crates, wedges and hanging bodies. Add parity cases for native manifold IDs, corner-only proximity and rotating stacks. General hull construction is outstanding. |
| [x] | **4. Playable Archer Range.** Orchard and Workshop now use the modern scalar polygon world, point-to-point revolute constraint, and centred distance spring. | Existing aiming, scoring, level progression and replay work through the normal DemoApp entry. Keep the tests for all three Workshop hits and steady-state allocations. |

The playable subset rebuilds constraints each game tick, uses Xui’s incremental sweep and performs iterative scalar solves. Native graph scheduling, the dynamic tree, complete joint modes and whole-world parity remain tracked below.

## Larger work packages

- [ ] **World and storage.** Complete generational IDs, pools, world configuration, multiple shapes per body and create/destroy operations. Exercise stale handles and repeated slot reuse.
- [ ] **Queries and collision.** Complete primitive geometry, hulls, GJK distance, casts, AABBs and remaining segment, polygon, capsule and chain manifolds. Compare native hit fractions, normals, point IDs and near-degenerate cases.
- [ ] **Pair management.** Port dynamic_tree.c, broad_phase.c and persistent contacts, filters, sensors and events. Check query results and begin/end transitions as bodies move and shapes disappear.
- [ ] **World solver.** Complete constraint graph, islands, solver sets, sleep/wake, force and impulse APIs, and solver stage ordering. Compare stacks and island split/merge scenes with native runs.
- [ ] **Joint families.** Complete revolute and distance joints including limits and motors, then prismatic, wheel, weld, motor, mover and pogo joints. Use upstream joint scenes to measure constraint errors over time.
- [ ] **Fast motion.** Port continuous collision and time-of-impact paths. Check a fast moving body against a thin obstacle at multiple fixed timesteps.
- [ ] **Throughput and platform verification.** Benchmark scalar first, then port four/eight-lane contact kernels and task scheduling. Measure simulation time and allocation separately on desktop x64/arm64, mobile AOT and WASM. Compare one-worker and many-worker outcomes.
- [ ] **Remaining public surface.** Inventory the pinned headers against implemented APIs. Track mover helpers, debug drawing, recording, replay and snapshots individually. Validate save/restore and replay with native fixtures where formats are shared.

## Regenerating the first native cases

The test assembly embeds the resulting records, so managed CI can run without a C compiler or native physics dependency. From the Xui repository root on Linux, set BOX2D_SRC to the pinned upstream checkout and run:

```sh
gcc -std=gnu17 -O2 -DNDEBUG -ffp-contract=off -I"$BOX2D_SRC/include" \
    "$BOX2D_SRC"/src/*.c Xui/Core/Core.Tests/Physics/Native/circle_reference.c \
    -lm -pthread -o /tmp/xui-circle-reference
/tmp/xui-circle-reference > Xui/Core/Core.Tests/Physics/Native/circle_reference.txt
dotnet test Xui/Core/Core.Tests --filter FullyQualifiedName~Box2DNativeParityTests
```

Compare hit flags, point counts and IDs exactly. The initial float comparisons allow an absolute error of 0.000001. Set scene-specific tolerances when adding multi-step tests and report the first divergent step alongside accumulated drift.

Use the same compile command with `drop_reference.c` to regenerate `drop_reference.txt`. The drop test steps at 240 Hz and checks height within 5 mm and vertical speed within 0.01 m/s.

Use `bounce_reference.c` with the same compiler command to regenerate `bounce_reference.txt`. The reference disables sleep and contact recycling because the managed scalar path solves active bodies and rebuilds manifolds each step. A radius-0.5 m circle drops from 2 m with restitution 0.65. The test compares all 720 steps at 240 Hz within 0.1 mm and 0.001 m/s.
