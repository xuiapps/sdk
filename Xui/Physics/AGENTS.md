# Resuming the Xui physics ports

Read the repository AGENTS.md first. This directory contains two independent assemblies. Box2DLite derives from Box2D-Lite. Box2D is the single-precision managed port of modern Box2D. Shared/Body.cs compiles into both, so exercise both assemblies when changing it.

## Start here

The modern reference is Erin Catto’s **Box2D v3.2.0**, commit **178495ba35695aefe9c321e569d2277f06db3b90**. Start from the commit even when the upstream default branch has moved. [Pinned upstream tree](https://github.com/erincatto/box2d/tree/178495ba35695aefe9c321e569d2277f06db3b90)

1. Check the current default branch, open physics PRs and their ancestry. A later milestone may still live on a stacked branch.
2. Read [the modern port ledger](Box2D/TODO.md) for completed slices, the effort-weighted percentage, measured discrepancies, planned game levels and next acceptance check. Read [the source map](../../NOTICES-Box2D.md) to find the native implementation for the subsystem.
3. Run the existing baseline before editing. The C fixture sources, embedded native output and comparison tests live in Xui/Core/Core.Tests/Physics. The project SDK is specified by global.json. Run commands below from the repository root.
4. At each stopping point, update the ledger with the tested scope, reference revision, remaining differences, next reproducible check and updated total estimate. Put evidence and the branch/commit in the PR so resumption needs neither chat history nor a previous machine’s temporary files.

## Porting principles

Translate the pinned C directly where it defines behavior. Preserve coordinate frames, shape dispatch, feature IDs, solver order, constants, units and operation order. Document C# storage and API adaptations and measure their effect. Prefer contiguous reusable storage and caller-provided spans on hot paths. Verify allocations after warm-up. Keep the application’s managed build independent of native Box2D.

Retain upstream SPDX copyright and license lines on translations. Add permanent commit links in the modern source map and keep the original MIT license and notice embedded. Keep Lite attribution separate. Mark unported subsystems explicitly in the ledger. Give each new subsystem a native comparison and a playable acceptance case where practical.

## Verification

    dotnet test Xui/Core/Core.Tests --filter FullyQualifiedName~Physics
    dotnet test Xui/Tests/Component --filter FullyQualifiedName~ArcherRangeTest
    dotnet test Xui/Tests/Memory --filter FullyQualifiedName~BoxPhysicsAllocationTest

The component tests render game frames to SVG in the test output. Inspect and share a frame for visual changes. The tower fixture compares transforms and impulses at fixed checkpoints. Use its trace to find the first divergent tick. Compare IDs and memberships exactly, floating-point results with documented scene-specific tolerances, and steady-state allocations independently.

To regenerate native expectations, fetch the upstream repository into a separate checkout, detach at the pinned SHA and verify it with git rev-parse HEAD. Set BOX2D_SRC to that checkout and use the Linux compiler flags in [the fixture instructions](Box2D/TODO.md). Generate to a temporary file first and diff against the committed record. CI reads embedded records.

For example, reproduce the tree query record from a fresh checkout with these commands.

```sh
git clone https://github.com/erincatto/box2d.git ../box2d-reference
git -C ../box2d-reference checkout --detach 178495ba35695aefe9c321e569d2277f06db3b90
BOX2D_SRC=../box2d-reference
gcc -std=gnu17 -O2 -DNDEBUG -ffp-contract=off -I"$BOX2D_SRC/include" \
    "$BOX2D_SRC"/src/*.c Xui/Core/Core.Tests/Physics/Native/tree_reference.c \
    -lm -pthread -o /tmp/xui-tree-reference
/tmp/xui-tree-reference > /tmp/xui-tree-reference.txt
diff -u Xui/Core/Core.Tests/Physics/Native/tree_reference.txt /tmp/xui-tree-reference.txt
```

## Updating the upstream revision

Reproduce the existing fixtures at the old pin first. In a separate checkout resolve the candidate tag to its full SHA. Diff the two revisions across the mapped source files, public headers, constants, defaults and license. Run the same fixture programs against both revisions with the same compiler flags. Record intentional behavior or ABI changes, including cases with unchanged output. Add a fixture for any changed behavior the current suite misses.

Port and review the differences by subsystem. Keep old and candidate results distinguishable during migration. Update expected records when the native difference is understood, then rerun the managed comparisons, game and allocation tests. Update pins in this file, the ledger, source map, license and affected headers together when adopting the revision. Document any remaining mixed-version subsystem explicitly.

Group ongoing port work into draft PR checkpoints roughly four percentage points apart. At each checkpoint record the actual earned estimate in Box2D/TODO.md, commit the tested changes, and attach visual evidence for playable features.
