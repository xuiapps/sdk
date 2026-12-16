# Managed Box2D port

Upstream is native Box2D **v3.2.0**, commit **178495ba35695aefe9c321e569d2277f06db3b90**. Source paths below refer to that revision. Port and test against this pin until an explicit upstream update. [Pinned source](https://github.com/erincatto/box2d/tree/178495ba35695aefe9c321e569d2277f06db3b90)

The new assembly uses single-precision metres and value types. All eleven Archer Range levels use this assembly. The independent Box2DLite assembly remains available to other callers. During early iterations, compare the same inputs against native reference outputs before adopting a new subsystem. Mark a slice complete when the implementation, tests, and upstream references land together.

## First playable milestones

| State | Iteration and upstream scope | Observable result and acceptance check |
| --- | --- | --- |
| [x] | **1. Circle queries and contacts.** Circle point test, mass and ray cast from geometry.c. Circle–circle and capsule–circle local manifolds from manifold.c, plus their normalization and transform helpers. | Cast a finite ray or inspect the normal, point and signed separation for a shape pair. Compare touches, initial overlaps, degenerate rays, speculative contacts, misses and rotated offsets against the pinned C build. |
| [x] | **2. Drop, bounce and rest.** World stepping accepts circle and capsule bodies, rounded contacts and restitution. | Compare the ball’s height and vertical velocity on every step of a three-second drop onto a capsule. Check mixed polygon/round contacts and resting stability. |
| Partial | **3. Stack and topple crates.** The range uses two-point polygon face clipping, stable vertex-pair IDs, speculative face contacts, and shared Xui polygon mass/geometry. | Workshop exercises crates, wedges and hanging bodies. Add parity cases for native manifold IDs, corner-only proximity and rotating stacks. Unordered inputs now use the native hull construction algorithm. |
| [x] | **4. Playable Archer Range.** Orchard and Workshop now use the modern scalar polygon world, point-to-point revolute constraint, and centred distance spring. | Existing aiming, scoring, level progression and replay work through the normal DemoApp entry. Keep the tests for all three Workshop hits and steady-state allocations. |

## Full-port estimate after Freight Dock

**96.5 of 100 engineering points (about 97%).** This weights the work packages agreed for the port. It measures engineering scope. Exact trajectory agreement, every C entry point and every target ABI have separate acceptance checks. The Siege Tower regression bounds pose error through five seconds. Cross-engine deterministic replay still needs comparisons in other mixed scenes.

| Work package | Budget | Earned | Verification or remaining work |
| --- | ---: | ---: | --- |
| Geometry, queries and manifolds | 17 | 17 | Primitive and hull fixtures, character planes, terrain, tree box sweeps and partial rebuilds |
| World API and storage | 11 | 10.5 | Editable fixture density, material and filter, primary shape IDs and open/closed chain ownership. Finish runtime enable/disable and translation/rotation locks. |
| Broad phase, contacts and events | 12 | 12 | Pair persistence, events, sensors and manifold recycling |
| Solver, islands and sleep | 19 | 18 | Per-island splits, per-body sleep policy, material mixing, rolling resistance and conveyors. Match long mixed-scene impulses and solver ordering. |
| Joints | 9 | 8.5 | All nine upstream families. Audit the remaining in-place options and joint events against the pin. |
| Sweeps and continuous collision | 9 | 9 | Linear, rotating and moving-pair tests. Expand cross-engine regression scenes as changes land. |
| Scheduling and SIMD | 9 | 8.5 | Body stages, graph colors, worker and 4/8-lane kernels. Native task stage scheduling and overflow profiling remain. |
| Remaining public API, tools and replay | 6 | 5.5 | In-memory world forks, rewind, debug draw and radial impulses. Native snapshot and recording formats, custom filter/pre-solve callbacks and profiler API remain. |
| Native comparison, performance and platform verification | 8 | 7.5 | Native C fixtures, x64, Chromium WASM. Measure arm64 desktop and mobile AOT on devices. |

### Freight Dock and the native reference fixtures

Lift a parcel, move it across the bay and lower it onto the receiving platform. Pogo suspension carries the load, a mover drives the carriage and motor springs hold the parcel upright. The storyboard drives the same three controls as the browser. Regenerate the following fixtures with the pinned C build command below.

- `drive_reference.c` exercises relative motor velocities, springs, pogo and mover constraints. `spring_cap_reference.c` tests asymmetric spring caps and a rest-length change over 300 steps. Its peak force difference was 0.00037 N.
- `recycle_reference.c` compares the recycle count, center and velocity for 120 resting and rolling steps. Recycled points retain their original solver anchors. Rotation updates separation.
- `conveyor_reference.c` compares 120 steps of belt motion, spin and rolling drag. `radial_reference.c` compares signed linear and angular impulses at 49 origins including interior points.
- The split regression separates one touching pair while a second pair sleeps. The partial rebuild retains untouched tree branches. Compound loops rotate and translate as one body and retire all edge IDs together.
- A warmed Linux x64 Release run on 256 resting boxes, 600 measured steps and eight solver iterations took 0.315–0.401 ms/step with four lanes and 0.260–0.315 ms/step with eight. Both allocated zero bytes on the stepping thread. These ranges describe this scene and machine.

### Special ranges and their acceptance checks

| Range | Player objective | Physics check |
| --- | --- | --- |
| Siege Tower (playable) | Knock three stacked crates out of place with stones. A hit low on the tower can clear it in one shot. | Measure the first impact, rotation of indirectly struck blocks and subsequent trajectory against native. |
| Sleeping Quarry (playable) | Displace three marked blocks without disturbing the two slate pockets. | Tests exercise clean and disturbed pockets. The HUD counts sleeping slate in each pocket. A high shot wakes the near nine while the far nine remain asleep. |
| Parcel Relay (playable) | Time three parcels to meet couriers on a crossing belt. Retry a miss or continue to the next dock after a delivery. | The oriented boxes move across each other in one tick. Only a shared impact advances the score. At the final dock the parcel rides on the tip of a rotating arm. |
| Signal Works (playable) | Turn each signal through its clear quadrant. | The red stop intersects the swept arm between two clear end poses. A blocked attempt can be retried in the opposite direction. |
| Cart Run (playable) | Shoot the start signal and send the delivery cart over two bumps and through all three flags. | Each tire spins under a torque-limited motor and moves independently along a sprung axle. A missed signal leaves the cart parked. |
| Needle Gate (playable) | Aim through a fixed opening at three targets. A red stone marks a predicted graze even when the centre line fits. | Test an actual clipped shot followed by three clean hits. High-speed stones cross the gate’s thickness within one tick. Parcel Relay exercises translating targets. |
| Switchyard (playable) | Fly an arrow through three numbered signals in order. Each signal raises the gate ahead. | Two sliders reach their upper stops. A crate jams the third against the overhead beam. |
| Bank Shot (playable) | Rebound off the overhead rail to strike each target. Direct shots earn no points. | Two tree queries predict a face hit and its reflection. Zero-gravity stones bounce in the rigid-body world. |
| Freight Dock (playable) | Raise, transfer and lower a parcel. | The actuator, suspension and clamp complete a three-stage delivery. |
| Avalanche (planned) | Break a retaining wall to release hundreds of blocks. | Measure steady-state allocations and frame cost, then compare scalar, SIMD and worker-count outcomes. |

### Siege Tower native comparison

Build `tower_reference.c` with the compiler flags below and write its stdout to `tower_reference.txt`. Both worlds settle for 120 ticks before launch and advance at 240 Hz. The native fixture disables sleep, continuous collision and contact recycling. The managed test writes native and managed poses side by side to `TowerComparison.txt` in the test output directory.

Both bottom blocks first move more than 2 cm on tick 137. At the sampled checkpoints through tick 136 all three centres agree within 1 mm. Through tick 138 the differences stay below 1 cm. By tick 144 all three blocks rotate in the same direction in both engines. In the initial game release the bottom block's position differed by 7.7 cm at tick 144 and 1.12 m at tick 240. Later it leaves the finite floor. Full stack trajectory parity remains open. Next compare the mixed circle/box and box/box manifold IDs and impulses around ticks 137–139 before changing solver behavior.

At the historical checkpoint before graph scheduling and the polygon/capsule dispatch fix, the updated scalar restitution pass included warm-start compression and revisits the supporting contacts when a restitutive pair is present. The native stone impulse at tick 137 is 10.089 N·s and the managed impulse is 9.889 N·s. Both use contact ID zero and apply zero stone impulse on ticks 138 and 139. On tick 139 native retains a zero-impulse stone contact while Xui drops it. With these changes the bottom block differs by 0.87 cm at tick 144 and 17.5 cm at tick 240. Relaxation solves both normals before either friction impulse in each two-point manifold. The bottom/middle crate pair agrees on point IDs 513 and 768 on all three impact ticks. On tick 137 the first point still carries 0.899 N·s in Xui versus 0.340 N·s in native. Next compare graph ordering, iteration count and the broad-phase contact lifetime.

The scalar contact scheduler now retains colors across steps, assigns dynamic pairs from the low end and static pairs from the high end, and solves overflow first. The default step uses native’s single push iteration. Restitution propagation is opt-in. Ordering mixed polygon/capsule contacts the same way as the pinned native registry resolves the second-tick discrepancy. With the plinth created either before or after the crates, both support impulses stay within 0.001 N·s of native on ticks 137–139. At tick 138 the first point measures 0.0802164 N·s versus native’s 0.0802115 N·s. The bottom-crate position error is 0.0092 mm at one second and 3.13 mm at five seconds in the recorded Linux run. Joints still use a separate scalar loop.

On the current Linux x64 build, tick 137 gives stone impulses of 10.088562 (managed) and 10.0885563 N·s (native). Support point 513 gives 0.3402487 and 0.3402452 N·s respectively. Across all three crate centres and both registration orders the largest sampled error through tick 240 is 0.0092 mm, increasing to 3.13 mm through tick 1200. The test gates both timelines through one second at 0.1 mm and 0.0002 rad, and thereafter through five seconds at 5 mm and 0.02 rad. These are scene-specific bounds.

For a playable overflow stress case, add a breakable quarry platform supported by 24 pegs. Shooting the pegs changes the active contact set. Verify that surviving supports retain their colors and continue carrying the platform.

Regenerate `box_reference.txt` with `box_reference.c` using the same flags as the other native cases. Six native calls cover all four speculative box corners, a diagonal miss outside the distance threshold, and an offset face with two contact IDs.

## Dynamic AABB tree checkpoint

DynamicTree supports proxy creation, removal, movement, insertion rotations, perimeter-based sibling selection and inclusive overlap queries with 64-bit category filtering. C# uses pooled node indices for proxy IDs, explicit child links, cached subtree masks and stackless traversal. The stable comparison key across engines is the application label. Raw IDs may be reused and traversal order is unspecified.

Run DynamicTreeTests or the physics filter. Regenerate `tree_reference.txt` from `tree_reference.c` using the pinned fixture command below. Its 182 operations include 69 queries, verified against native and a linear scan. The test emits `Box2D.QuarryQuery.svg`. The allocation test moves and queries a proxy 1,000 times after warm-up.

World.Step maintains proxies for every body, updates them even when application code teleports static scenery and buffers new or moved proxies for queries when their tight bounds escape their fat bounds. The managed adapter retains a 5 cm margin to amortize reinsertion and rechecks the exact 2 cm speculative gap before admitting a pair. It sorts candidate IDs before building contacts. BroadPhaseTests compares the world adapter with an independent sweep and a full scan for 96 bodies over 80 frames. It also checks the exact speculative boundary and the next representable float outside it. Both Siege Tower creation orders still pass the native impulse and pose limits.

The world keeps overlapping fat-bound pairs and tests their tight bounds every step. Changing a filter invalidates contact state on the next step. Regenerate `filter_reference.txt` from `filter_reference.c` with the fixture command below. ContactLifecycleTests compares begin/end transitions across eight native scenarios, including refiltering a pair that stays eligible.

Regenerate `sensor_reference.txt` from `sensor_reference.c` using the pinned fixture command. The first 24 records cover a moving circle, boundary contact and refiltering. The next 546 sample a capsule against a triangle at three angles. SensorTests also covers static sensors visiting each other. Managed sensors use GJK distance, radii and the native overlap tolerance. Both proxy cores are supplied in a common frame. Large-world transforms remain open. Rotating sensor sweeps and custom callbacks remain open.

Regenerate `removal_reference.txt` from `removal_reference.c` using the pinned fixture command. Compare all four contact/sensor event counts across 12 steps, including removal of both ends of a sensor pair before the next step. Managed body references keep their identity after removal. The world compacts registration indices and remaps surviving candidates in linear time in body and candidate counts. Native generational IDs, pools and independently removable shapes remain open.

Regenerate `ray_tree_reference.txt` from `ray_tree_reference.c` with the pinned fixture command. The first 128 masked casts span a grid of 128 boxes. Repeat after rebuilding and compare nearest label and fraction with the native tree and polygon casts. Across those 128 rays the managed index visited 3,730 nodes before rebuilding and 3,122 afterward. The managed full rebuild uses upstream's longest-axis spatial midpoint partition, pooled node IDs and reusable scratch space. Native partial rebuilds and cache-ordered node layout remain open.

Regenerate `convex_reference.txt` from `convex_reference.c` using the pinned fixture command. Compare 297 rounded point, segment and triangle configurations against a rounded box. Assert both distance witnesses and shape-cast hit, fraction, point and normal. Casts retain the simplex between advances and accept a translation, maximum fraction and encroachment flag. Shapes keep a fixed orientation throughout a cast. Needle Gate uses these queries for the preview and sweeps fast stones during the simulation step.

Regenerate `continuous_reference.txt` from `continuous_reference.c` using the pinned fixture command. It compares first-step positions of a 600 m/s circle and box against a 5 cm wall at 30, 60, 120 and 240 Hz. Centre hits, edge hits and near misses each run with CCD enabled and disabled. Position tolerance is 1.5 mm. Circles and straight-moving solids use a translational convex cast. Turning polygons and capsules use the rotational sweep below. Continuous sensor events remain open. World contacts and restitution use the next step's usual solver.

Regenerate `sleep_reference.txt` from `sleep_reference.c` using the pinned fixture command. Compare each body's awake flag over 70 steps with two touching pairs sharing a static floor. Both pairs sleep on tick 30 at 60 Hz. A velocity edit wakes only the first pair on tick 61. The component storyboard tests local wake-up in Quarry. The memory suite writes `IslandStepTime.txt` for two 2,000-step runs with the same settled geometry and sleep disabled/enabled. One Linux Debug run measured 407.872 ms for 18 awake blocks and 0.861 ms for zero awake blocks, with zero allocated bytes in the sleeping loop. Timings are machine dependent.

Managed islands are rebuilt from current manifolds, pivots, sliders, wheels and springs at each active step. Static anchors do not connect dynamic islands. Fully sleeping sensor-free worlds check for edits and skip collision and solver work. Mixed worlds continue to collect contacts and sensor events while solving only awake constraints. Sleep is opt-in in the managed API. Native solver-set storage, incremental island maintenance and worker scheduling remain open.

Regenerate `prismatic_reference.txt` from `prismatic_reference.c` with the pinned fixture command. Compare 160 ticks of slider translation, speed and force at 60 Hz with a 12 N motor that reverses between two stops. Tolerances are 0.1 mm, 0.001 m/s and 0.002 N. An offset diagonal rail also exercises angular locking and wake-up. Switchyard uses eight scalar iterations per tick for the crate pinched between the gate and beam.

Regenerate `wheel_reference.txt` from `wheel_reference.c` using the pinned fixture command. Compare two 160-tick traces at 60 Hz with a 2 Hz suspension, 0.25 damping ratio and 0.8 N·m drive. Reverse the drive and kick the suspension in the opposite direction on tick 81. Repeat with ±8 cm travel stops. Compare every tick within 0.1 mm travel, 0.001 m/s axial speed, 0.001 rad/s rotational speed and 0.001 N·m motor torque. The cart uses two offset mounts on a moving chassis, 3 Hz springs and ±35 cm stops. The allocation suite exercises 1,200 warmed steps of repeated kicks and reversals.

Regenerate `rotating_reference.txt` from `rotating_reference.c` using the pinned fixture command. Native `b2ComputeTimeOfImpact` interpolates endpoint rotations and can miss intermediate non-tunneling collisions, so the reference samples 64 contiguous native sweeps over the intended constant-angular-speed motion. Compare the first hit fraction to within 0.003 at 30 and 240 Hz. The 16 paths exercise boxes and capsules turning in either direction, a translating pivot, a near miss and a full revolution.

Xui bounds the broad-phase query by the swept centre plus maximum extent. Its managed narrow phase reuses the native-derived GJK simplex, then advances each vertex conservatively against the current separating plane using its projected speed and a bound on projected acceleration due to rotation. It stops conservatively at the 64-iteration limit. Starting contact and subsequent same-tick impact are distinguished as described below.

Regenerate `moving_reference.txt` from `moving_reference.c` using the pinned fixture command. Native `b2ComputeTimeOfImpact` supplies 45 reference fractions for circles, capsules and boxes on five trajectories. Run at 30 and 240 Hz in both registration orders and compare both poses (8 mm) and shared fractions (0.001). Additional tests cover sensors and filters, waking a target, subsequent impulse transfer and a target stopped earlier by static scenery.

Set `Body.IsBullet` on one dynamic solid to enable moving-pair sweeps. The broad phase queries the bullet trajectory expanded by possible target travel, then checks the two individual swept bounds. The managed solver clips both bodies to their first shared impact and recomputes later candidates. Native comparison covers first-impact timing; this managed scheduling and the following discrete contact step are separate from native bullet scheduling. Sensors publish final overlaps and can opt into timed linear crossings. Static sweeps remain independent.

Regenerate `angular_pair_reference.txt` from `angular_pair_reference.c` using the pinned fixture command. Native `b2ComputeTimeOfImpact` runs on 128 contiguous angular intervals. The 30 paths exercise quarter turns, full turns, both directions, a courier with independent spin and misses on both sides. Test 30 and 240 Hz, both registration orders and both bullet roles. Compare hit classification and first-impact fraction (tolerance 0.003). Also check a capsule swinging beyond both endpoint bounds and a target arrested by a static wall before the second body arrives.

For two rotating shapes the managed sweep bounds the closing speed and acceleration of each vertex pair along the current separating normal. Candidate bounds include rotational travel for both bodies. The 64-iteration limit conservatively clips unfinished sweeps. Angular motion is measured about each body's centre of mass. The discrete solver handles the starting contact. The angular sweep then checks for departure and a later impact with the same shape.

The clearance search bounds core distance using interpolated local witnesses inside both convex shapes. It processes time intervals in order, ignores excursions within a 1.25 mm uncertainty band around the clearance threshold, and clips at the last proven time if it exhausts 256 probes. The reference `reentry_reference.c` uses pinned native GJK distance at 16,385 poses per path. Compare first returns to within 0.003 of a tick for 16 box/capsule paths, including clean departures and two complete turns. Run at 30 and 240 Hz with fixed and co-translating stops. In Signal Works station three, a long clockwise turn hits the starting pin with the opposite tip. The quarter turn finishes clear.

### Continuous sensor crossings

Native v3.2.0 samples sensor occupancy after integration. Xui retains that API and adds an opt-in stream of timed transitions for fixed-orientation linear travel. The broad phase queries both bodies’ possible travel, then GJK tests the convex hull of each straight relative trajectory. Bisection in each direction locates its boundaries. Split at the earlier solid impact when two bodies stop at different fractions. Circles may spin freely; rotating polygon and capsule pairs currently use final-pose occupancy only.

Regenerate `sensor_sweep_reference.txt` using the pinned fixture command and `sensor_sweep_reference.c`. Compare a tilted capsule sweeping across a triangle in six lanes and both directions with 16,385 native distance samples per path. The fraction tolerance is 0.00007 of a tick. Additional checks exercise time ordering across two sensors, a moving trigger, filters, a clipped path, and warmed allocations. Needle Gate uses the exit crossing to light the scanner after a stone clears its opening.

### Cart Run terrain and barrier

`AddCircleTerrain` builds an open static chain from directed segments, using the outermost points as ghosts. Each edge supports circular visitors on its right face. Regenerate `chain_reference.txt` from the matching C fixture. Compare 198 flat, convex and concave ghost configurations against native v3.2.0 for contact presence, normal, point and separation (1e-6). World tests cover the back face at speed and a wheel crossing internal seams. Chain contacts with polygons and capsules remain open.

`AddRevolute` adds a torque-limited drive and two angular stops to the existing point constraint. Cart Run raises a striped barrier when the start signal trips. The component storyboard runs through all three flags. Regenerate `revolute_reference.txt` with the matching C fixture. Compare 320 native steps including drive reversal, free travel and both stops. Tolerances are 0.005 rad in angle, 0.03 rad/s in speed and 0.01 N·m in torque. Angular spring mode remains open.

### Port checkpoints

The Cart Run hoist raises its suspended cargo using the same green start signal as the barrier. The distance joint supports offset anchors, rigid and spring modes, force-limited motors and length stops. Compare 300 winch steps with `winch_reference.c` at 60 Hz within 0.1 mm, 0.001 m/s and 0.002 N. Spring-force limits and editing settings on an existing joint remain open.

`force_reference.c` compares 120 steps of off-centre force, torque, impulses, damping, gravity scaling and unloaded coasting. Check position, linear and angular velocity within 0.0001. Set MaxLinearSpeed to apply a cap. The default allows the fast-motion levels to run at higher speeds. Body IDs use a free list independently of dense solver order. The stale-handle test keeps a survivor live through 2,048 reuses and checks world isolation.

Workshop builds a crate from unordered points. The hull fixture verifies exact vertex order for 128 native clouds, including welded and collinear input. The world ray fixture covers 189 capsule, polygon and one-sided segment queries. Needle Gate uses world filters for its aiming ray and stone cast. Query results see teleports before the next step. Updated proxies are queued once per changed pose.

Sleeping Quarry opts into four-lane normal and friction kernels. The scalar solver handles tails and the sequential overflow color. Over 240 steps both one- and two-point batches match the scalar poses and velocities within 1e-5. A Linux x64 Release measurement used 256 resting boxes, eight solver iterations, 300 warm-up and 600 measured steps per run. Scalar measured 0.342–0.345 ms/step and four lanes measured 0.265–0.298 ms/step, each with zero measured thread allocations. This measures a dense independent scene; mobile and mixed-scene performance remain open.

The hoist trolley now runs on a prescribed kinematic track. Compare the platform and passenger against 150 native steps of ascent, reversal and descent in `kinematic_reference.c` (0.003 m, 0.025 m/s). Regression tests cover waking a sleeping rider and a bullet hitting a moving platform without stopping its drive. Runtime body-type changes remain open.

Hit events choose the point with the greatest incoming speed above threshold and a positive compression impulse. Compare the event counts, approach speeds, points, normals and body event counts with the native hit fixture. Joint removal wakes connected bodies and retains collision suppression until their last suppressing joint disappears. Configure warm starts, contact hertz, damping, push speed, restitution threshold and an optional linear speed cap on the world.

An optional `ContactWorkers` pool splits sufficiently large non-overflow colors on complete manifold boundaries. Compare all 513 bodies for 60 steps with 1, 2 and 3 workers. Separate Release measurements with 1,024 resting boxes, 8 iterations and 600 warmed steps on this Linux runner measured 0.78 ms/step with one worker, 1.32 with two and 1.42 with three. All measured zero stepping-thread allocations. The default stays single-threaded. Benchmark on representative target hardware before enabling workers.

The hoist uses a rounded cargo body with a welded latch. Compare 12 mass, centroid and inertia records from `mass_reference.c` and 240 steps of rigid, soft and mixed weld responses from `weld_reference.c`. Each weld step compares position, angle, velocities, force and torque. The Cart Run debug overlay draws actual core outlines, anchors and contact normals in world coordinates. Its three-panel component test asserts that the cable shortens and the trolley carries the load across the yard. A memory test steps and draws a 257-body scene with a worker pool and checks for zero stepping-thread allocations after warm-up.

Eight-lane kernels use hardware-accelerated Vector256 when enabled. Four-lane kernels and the scalar path handle unsupported hardware, mixed manifold widths and tails. The scalar parity test exercises both one- and two-point manifolds. In two warmed Linux x64 runs per width (256 resting boxes, eight solver iterations, 600 measured steps), four lanes took 0.243–0.353 ms/step and eight lanes took 0.275–0.318 ms/step. Each run allocated zero bytes on the stepping thread. The timing ranges overlap, so eight lanes remain opt-in.

### Mixed-constraint verification

Regenerate `chain_hull_reference.c` and `mover_reference.c` with the pinned fixture flags below. The first compares contact counts, ordered IDs, normals, separation and points on 312 rotated box/capsule configurations around straight, convex and concave terrain. The second compares 81 limited plane projections, iteration counts, pushes and clipped velocities. Cart Run uses the general terrain factory. A 192-hinge scene with ground contacts reproduces every serial pose and velocity with two workers over 90 steps. The native sleep timeline still passes with retained island connectivity. Runtime type changes retain body identity, invalidate joint warm-start impulses and reconsider static pairs.

### Compound bodies, replay and substeps

The Cart Run chassis, detachable bumper and scanner share one center of mass. At the checkpoint the scanner releases the bumper. The native compound fixture compares mass, centroid, inertia, linear velocity and angular velocity before and after an off-center impulse and removal. World queries return the owning body, and sensor events identify the fixture. The fork test independently removes the bumper in two worlds and compares every pose and velocity for 180 ticks. Siege Tower lets the player rewind a shot with its warm contacts and previous ammunition. Forks are managed in-memory snapshots between steps. Native recordings and disk serialization remain open.

`StepFrame` generates contacts once per frame, warms, pushes, integrates and relaxes per substep, then publishes frame events. The 180 native records in `substep_reference.txt` compare lift-off, flight and landing at 1, 2, 4 and 8 substeps. Peak center error was 0.113 mm. Landing speed differed by up to 0.00971 m/s at tick 23. Long mixed articulated-scene parity is still a separate check.

### Closing the remaining differences

1. Keep the Siege Tower five-second regression green in both plinth registration orders. Add a long mixed joint/contact replay, and capture the first divergent per-point impulses if a scene exceeds its tolerances.
2. Finish the pinned public API audit around motion locks, body disable/enable, per-fixture event switches, pre-solve/filter callbacks and joint setters. Commands used in a replay need stable handle and ownership semantics.
3. Implement native snapshot/recording interoperability against `snapshot.c`, `recording.c` and `replay.c`. Test native-to-managed and managed-to-native loads, contact caches, seek, corrupt/truncated input and divergence reporting. The independent managed world fork already supports in-memory rewind.
4. Profile mixed workloads on arm64 desktop and iOS/Android AOT, including worker allocations and native versus managed step times. Keep scalar/SIMD and worker determinism tests in the same run.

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
