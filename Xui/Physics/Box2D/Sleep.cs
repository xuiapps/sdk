// Sleep thresholds and island-wide decisions adapted from Box2D v3.2.0, src/solver.c and src/island.c.
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-License-Identifier: MIT
using System.Numerics;
using System.Runtime.InteropServices;

namespace Xui.Physics.Box2D;

public sealed partial class Body
{
    public bool AllowSleep
    {
        get;
        set { field = value; if (!value) Wake(); }
    } = true;
    public float SleepThreshold
    {
        get;
        set { World.CheckNonnegative(value); field = value; Wake(); }
    } = .05f;
    internal int IslandIndex;
    internal bool Sleeping;
    internal float QuietTime, PreviousAngle;
    internal Vector2 PreviousPosition;
    /// <summary>Dynamic-body state after the last step or an explicit wake.</summary>
    public bool IsAwake => InvMass != 0 && !Sleeping;
    /// <summary>Wake this body. The next step propagates the wake across its connected island.</summary>
    public void Wake() { Sleeping = false; QuietTime = 0; }
}

public sealed partial class World
{
    private struct Island
    {
        internal int Parent, Size;
        internal bool HasAwake, HasSleeper, StillMoving;
    }

    private Island[] islands = [];
    private readonly HashSet<int> splitRoots = [];
    private bool[] splitMembers = [];
    public int LastSplitBodyCount { get; private set; }
    private bool topologyChanged, islandsDirty = true;
    private readonly List<Body> activeBodies = [];
    /// <summary>Full island connectivity rebuilds since world creation. New contacts can merge existing sets.</summary>
    public int IslandRebuildCount { get; private set; }
    private ReadOnlySpan<Body> SolverBodies =>
        CollectionsMarshal.AsSpan(EnableSleep ? activeBodies : bodies);

    public int AwakeBodyCount
    {
        get
        {
            int count = 0;
            foreach (var b in bodies) if (b.IsAwake) count++;
            return count;
        }
    }

    private bool CanRemainAsleep()
    {
        if (topologyChanged || sensors.Count != 0 || lastOverlaps.Count != 0 || exits.Count != 0) return false;
        foreach (var b in bodies)
            if (b.InMotion || b.Position != b.PreviousPosition || b.Angle != b.PreviousAngle ||
                b.FilterChanged || (b.Sleeping && (b.Velocity != default || b.AngularVelocity != 0))) return false;
        return true;
    }

    /// <summary>Allow connected dynamic bodies to sleep as a group. Disabled by default.</summary>
    public bool EnableSleep
    {
        get;
        set
        {
            if (value == field) return;
            field = value;
            islandsDirty = true;
            foreach (var b in bodies)
            {
                b.Wake();
                b.PreviousPosition = b.Position;
                b.PreviousAngle = b.Angle;
            }
        }
    }

    private int Root(int i)
    {
        while (i != islands[i].Parent)
        {
            islands[i].Parent = islands[islands[i].Parent].Parent;
            i = islands[i].Parent;
        }
        return i;
    }

    private void Connect(Body a, Body b)
    {
        if (a.InvMass == 0 || b.InvMass == 0) return;
        int x = Root(a.IslandIndex), y = Root(b.IslandIndex);
        if (x == y) return;
        if (islands[x].Size < islands[y].Size) (x, y) = (y, x);
        islands[y].Parent = x;
        islands[x].Size += islands[y].Size;
    }

    private void PrepareIslands()
    {
        if (islands.Length < bodies.Count) Array.Resize(ref islands, bodies.Capacity);
        bool rebuild = islandsDirty || topologyChanged;
        splitRoots.Clear();
        LastSplitBodyCount = 0;
        if (!rebuild)
            foreach (var pair in ended)
                if (pair.A.InvMass != 0 && pair.B.InvMass != 0) splitRoots.Add(Root(pair.A.IslandIndex));
        bool splitting = splitRoots.Count != 0;
        if (splitting)
        {
            if (splitMembers.Length < bodies.Count) Array.Resize(ref splitMembers, bodies.Capacity);
            // Capture membership before resetting any of the old roots.
            for (int i = 0; i < bodies.Count; i++)
            {
                splitMembers[i] = splitRoots.Contains(Root(i));
                if (splitMembers[i]) LastSplitBodyCount++;
            }
        }
        bool movingSupport = false;
        for (int i = 0; i < bodies.Count; i++)
        {
            var b = bodies[i];
            b.IslandIndex = i;
            if (rebuild || (splitting && splitMembers[i])) islands[i] = new Island { Parent = i, Size = 1 };
            else islands[i].HasAwake = islands[i].HasSleeper = islands[i].StillMoving = false;
            bool moved = b.Position != b.PreviousPosition || b.Angle != b.PreviousAngle;
            movingSupport |= b.InvMass == 0 && (moved || b.InMotion);
            if (moved || b.FilterChanged || (b.Sleeping && (b.Velocity != default || b.AngularVelocity != 0))) b.Wake();
        }
        foreach (var pair in began) { pair.A.Wake(); pair.B.Wake(); }
        foreach (var pair in ended) { pair.A.Wake(); pair.B.Wake(); }
        if (rebuild || splitting || movingSupport)
        {
            foreach (var pair in lastManifolds) Join(pair.A, pair.B);
            foreach (var joint in graphJoints) Join(joint.A, joint.B);
        }
        if (!rebuild)
            foreach (var pair in began) Connect(pair.A, pair.B);
        if (rebuild) IslandRebuildCount++;
        islandsDirty = false;
        activeBodies.Clear();
        foreach (var b in bodies)
        {
            if (b.InvMass == 0) continue;
            ref var island = ref islands[Root(b.IslandIndex)];
            island.HasAwake |= b.IsAwake;
            island.HasSleeper |= b.Sleeping;
        }
        foreach (var b in bodies)
        {
            var island = islands[Root(b.IslandIndex)];
            if (island.HasAwake && island.HasSleeper) b.Wake();
            if (b.IsAwake || b.IsKinematic) activeBodies.Add(b);
            b.PreviousPosition = b.Position;
            b.PreviousAngle = b.Angle;
        }

        void Join(Body a, Body b)
        {
            if (a.InvMass == 0 && (a.InMotion || a.PreviousPosition != a.Position || a.PreviousAngle != a.Angle)) b.Wake();
            if (b.InvMass == 0 && (b.InMotion || b.PreviousPosition != b.Position || b.PreviousAngle != b.Angle)) a.Wake();
            if (rebuild || (splitting && (splitMembers[a.IslandIndex] || splitMembers[b.IslandIndex]))) Connect(a, b);
        }
    }

    private void FinishIslands(float seconds)
    {
        foreach (var b in bodies)
        {
            if (!b.IsAwake) continue;
            float radius = b.MaximumExtent;
            float speed = b.Velocity.Length() + MathF.Abs(b.AngularVelocity) * radius;
            float motion = Vector2.Distance(b.Position, b.PreviousPosition) + MathF.Abs(b.Angle - b.PreviousAngle) * radius;
            b.QuietTime = MathF.Max(speed, .5f * motion / seconds) > b.SleepThreshold || !b.AllowSleep ? 0 : b.QuietTime + seconds;
            islands[Root(b.IslandIndex)].StillMoving |= b.QuietTime < .5f;
            b.PreviousPosition = b.Position;
            b.PreviousAngle = b.Angle;
        }
        foreach (var b in bodies)
        {
            if (!b.IsAwake || islands[Root(b.IslandIndex)].StillMoving) continue;
            b.Sleeping = true;
            b.MotionFraction = 1;
            b.Velocity = default;
            b.AngularVelocity = 0;
        }
    }

    // Preserve contact query results and cached impulses while skipping sleeping constraints.
    private int PartitionSleepingContacts()
    {
        int count = 0;
        foreach (var c in contacts) if (c.A.IsAwake || c.B.IsAwake) count++;
        if (count == contacts.Count || count == 0) return count;
        CollectionsMarshal.SetCount(sortedContacts, contacts.Count);
        int awake = 0, sleeping = count;
        foreach (var c in contacts) sortedContacts[c.A.IsAwake || c.B.IsAwake ? awake++ : sleeping++] = c;
        (contacts, sortedContacts) = (sortedContacts, contacts);
        return count;
    }
}
