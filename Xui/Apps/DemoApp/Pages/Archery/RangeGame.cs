using System.Numerics;
using Xui.Physics.Box2D;

namespace Xui.Apps.DemoApp.Pages.Archery;

public enum RangeLevel { Orchard, Workshop, Siege, Quarry, Switchyard, Bank, Needle, Cart, SignalWorks, ParcelRelay, FreightDock, LoadingRamp, ColdStore, ReturnLoad, PrintWorks, Ferry, Foundry, Glassworks, LastTrain }

public sealed class RangeGame
{
    internal const float Tick = 1f / 240;
    internal static readonly Vector2 Bow = new(2, 2.4f);
    internal World World { get; private set; } = new();
    internal readonly List<Body> Stands = [], Crates = [], Links = [];
    private readonly List<Vector2> protectedOrigins = [];
    public (int Left, int Right) SleepingSlate
    {
        get
        {
            int left = 0, right = 0;
            for (int i = 0; i < protectedOrigins.Count; i++)
            {
                if (Crates[i].IsAwake) continue;
                if (protectedOrigins[i].X < TowerX) left++; else right++;
            }
            return (left, right);
        }
    }
    public bool QuarryDisturbed { get; private set; }
    internal readonly List<PrismaticJoint> GateMotors = [];
    public float GateTravel(int gate) => GateMotors[gate].Translation;
    public ForkliftYard? Yard { get; }
    internal FreightDock? Dock { get; }
    public void DispatchFreight() => Dock?.Dispatch();
    public bool FreightMoving => Dock?.Running == true;
    internal ParcelRelay? Relay { get; }
    internal CartRun? Cart { get; }
    public bool ShowPhysics { get; private set; }
    public void TogglePhysics() => ShowPhysics = !ShowPhysics;
    public float? CableLength => Cart?.Hoist.Length;
    public float? TrolleyX => Cart?.Trolley.Position.X;
    public bool BumperReleased => Cart?.ReleasedBumper != null;
    public Vector2? CartPosition => Cart?.Chassis.Position;
    internal bool UsesStones => Level is RangeLevel.Siege or RangeLevel.Quarry or RangeLevel.Bank or RangeLevel.Needle;
    private const float BankRadius = .16f;
    private readonly bool[] banked = new bool[6];
    private readonly DynamicTree? guide;
    private int railProxy;
    private readonly (Vector2 Stop, Vector2 FreeEnd)?[] needleSweeps = new (Vector2, Vector2)?[6];
    internal (Vector2 Stop, Vector2 FreeEnd)? GateTrace { get; private set; }
    internal Body? GateSensor { get; }
    public bool PassedScanner { get; private set; }
    public bool ClippedGate { get; private set; }
    internal const float TowerX = 12;
    internal readonly Body[] Targets = new Body[3];
    internal Body? SpringTop { get; private set; }
    public RangeLevel Level { get; }
    internal readonly Body?[] Arrows = new Body?[6];
    internal readonly bool[] Hits = new bool[3];
    public int Shots { get; private set; }
    public int Score { get; private set; }
    private float elapsed;
    internal bool InMotion
    {
        get
        {
            if (Yard != null) return Yard.InMotion;
            if (Dock != null) return Dock.Running;
            if (Level is RangeLevel.SignalWorks or RangeLevel.ParcelRelay) return false;
            if (Cart is { Started: true }) return !Finished;
            if (Level == RangeLevel.Quarry && Finished) return false;
            if (Level == RangeLevel.Orchard) return Shots > 0 && elapsed < 4;
            if (elapsed < 4) return true;
            foreach (var target in Targets) if (Moving(target)) return true;
            foreach (var link in Links) if (Moving(link)) return true;
            foreach (var crate in Crates) if (Moving(crate)) return true;
            foreach (var arrow in Arrows) if (arrow != null && Moving(arrow)) return true;
            return false;
        }
    }

    private static bool Moving(Body body) => body.Position.X is >= -1 and <= 25 && body.Position.Y >= -1 &&
        (body.Velocity.LengthSquared() > .0004f || MathF.Abs(body.AngularVelocity) > .02f);
    public bool Cleared => Score == 3 && !QuarryDisturbed && (Level != RangeLevel.Quarry || elapsed >= 4);
    public bool Finished => Cleared || QuarryDisturbed || (Cart is { Started: true } && elapsed >= 12) || (Shots == Arrows.Length && elapsed >= 4 && Cart is not { Started: true });

    public RangeGame(RangeLevel level = RangeLevel.Orchard)
    {
        Level = level;
        var floor = World.AddBox(new(12, -.5f), new(30, 1), 0);
        int shift = Array.FindIndex(DeliveryJob.Shifts, job => job.Level == level);
        if (shift >= 0)
        {
            Targets = [];
            Yard = new(World, shift);
            return;
        }
        if (level == RangeLevel.FreightDock)
        {
            Targets = [];
            Dock = new(World);
            return;
        }
        if (level == RangeLevel.ParcelRelay)
        {
            World.Gravity = default;
            Targets = [];
            Relay = new(World);
            return;
        }
        if (level == RangeLevel.SignalWorks)
        {
            World.Gravity = default;
            for (int i = 0; i < Targets.Length; i++)
            {
                Vector2 center = new(4 + 8 * i, 5);
                Targets[i] = World.AddBox(center, new(5, .15f), 1);
                var stop = i == 2 ? new Vector2(2.1f, .29f) : new Vector2(1.65f, i == 1 ? -1.65f : 1.65f);
                Stands.Add(World.AddCircle(center + stop, .22f, 0));
            }
            return;
        }
        if (level == RangeLevel.Cart)
        {
            Cart = new(World);
            Targets = [];
            Stands.Add(World.AddCapsule(new(10, -.45f), new(12, -.45f), .8f, 0));
            Stands.AddRange(World.AddTerrain([new(18, 0), new(17, 0), new(16, .25f), new(15, .25f), new(14, 0), new(13, 0)]));
            return;
        }
        if (level == RangeLevel.Needle)
        {
            World.Gravity = Vector2.Zero;
            AddGatePanel(0, 1.65f);
            AddGatePanel(3.4f, 9.5f);
            GateSensor = World.AddBox(new(9.4f, 3), new(.08f, 6), 0, isSensor: true);
            GateSensor.EnableSensorEvents = GateSensor.EnableSensorSweeps = true;
            for (int i = 0; i < Targets.Length; i++)
                Targets[i] = World.AddBox(new(18, 1 + 1.8f * i), new(1.2f), 0);
            return;
        }
        if (level == RangeLevel.Bank)
        {
            World.Gravity = Vector2.Zero;
            guide = new DynamicTree();
            AddGuideBox(floor);
            var rail = World.AddBox(new(12, 7.25f), new(22, .5f), 0);
            rail.Friction = 0;
            rail.Restitution = 1;
            railProxy = AddGuideBox(rail);
            Stands.Add(rail);
            for (int i = 0; i < Targets.Length; i++)
            {
                Targets[i] = World.AddBox(new(10.9f + 4.45f * i, 2.4f), new(1.2f), 0);
                AddGuideBox(Targets[i]);
            }
            guide.Rebuild();
            return;
        }
        if (level == RangeLevel.Switchyard)
        {
            for (int i = 0; i < Targets.Length; i++)
            {
                float x = 7 + 5 * i;
                Targets[i] = World.AddCircle(new(x, i == 2 ? 2.6f : 3.5f), .68f, 0, isSensor: true);
                Targets[i].EnableSensorEvents = true;
                var gate = World.AddBox(new(x + 2, 2.5f), new(.32f, 5), 1);
                Stands.Add(gate);
                GateMotors.Add(World.AddPrismatic(floor, gate, gate.Position, Vector2.UnitY, 0, 5.2f, 1800));
            }
            Crates.Add(World.AddBox(new(19, 5.4f), new(.9f, .8f), .5f));
            Stands.Add(World.AddBox(new(19, 10.1f), new(1.6f, .4f), 0));
            return;
        }
        if (UsesStones)
        {
            if (level == RangeLevel.Quarry) BuildQuarry();
            Stands.Add(World.AddCapsule(new(9, .25f), new(15, .25f), .25f, 0));
            for (int i = 0; i < Targets.Length; i++)
                Targets[i] = World.AddBox(new(TowerX, 1.1f + 1.2f * i), new(1.2f), .55f);
            return;
        }
        if (Level == RangeLevel.Workshop) { BuildWorkshop(); return; }
        for (int i = 0; i < 3; i++)
        {
            float x = 10 + 4.5f * i, height = 1.4f + 1.6f * i;
            Stands.Add(World.AddBox(new(x, height / 2), new(.54f, height), 0));
            Targets[i] = World.AddBox(new(x, height + .6f), new(1.2f), .38f);
        }
    }

    private void AddGatePanel(float bottom, float top)
    {
        const float left = 5.6f, right = 6.4f;
        Stands.Add(World.AddBox(new(6, (bottom + top) / 2), new(right - left, top - bottom), 0));
        Stands[^1].Filter = new(8, ulong.MaxValue);
    }

    internal CastResult NeedleGuide(Vector2 translation, float radius)
    {
        if (radius == 0) return World.CastRay(new(Bow, translation), out _, new QueryFilter(1, 8));
        ReadOnlySpan<Vector2> origin = [Bow];
        return World.CastShape(new(origin, radius), translation, out _, filter: new QueryFilter(1, 8));
    }

    private int AddGuideBox(Body body)
    {
        var extent = body.HalfSize + new Vector2(BankRadius);
        return guide!.CreateProxy(new(body.Position - extent, body.Position + extent));
    }

    // Centre-line guide for the flat faces. Rounded corner impacts can differ by one stone radius.
    internal bool BankGuide(Vector2 aim, out Vector2 first, out Vector2 reflected)
    {
        var direction = Vector2.Normalize(aim);
        var hit = guide!.CastRay(new(Bow, 28 * direction), out int id, out _);
        first = hit.Hit ? hit.Point : Bow + 28 * direction;
        reflected = first;
        if (id != railProxy || hit.Normal == default) return false;
        direction = Vector2.Reflect(direction, hit.Normal);
        var start = first + .001f * direction;
        var next = guide.CastRay(new(start, 24 * direction), out _, out _);
        reflected = next.Hit ? next.Point : start + 24 * direction;
        return true;
    }

    private void BuildQuarry()
    {
        World.EnableWideContacts = true;
        World.EnableSleep = true;
        // Stepped quarry faces leave a low firing lane through the marked pocket.
        foreach (float x in new[] { 6f, 19.5f })
        {
            float top = x < TowerX ? 5.2f : 3.8f;
            Stands.Add(World.AddBox(new(x, top - .18f), new(4.4f, .36f), 0));
            for (int row = 0; row < 3; row++)
                for (int column = 0; column < 4 - row; column++)
                {
                    Vector2 center = new(x + (column - (3 - row) * .5f) * .94f, top + .36f + row * .72f);
                    Crates.Add(World.AddBox(center, new(.92f, .72f), .55f));
                    protectedOrigins.Add(center);
                }
        }
    }

    private void BuildWorkshop()
    {
        // Two courses of crates and a lintel hold the first target.
        for (int row = 0; row < 2; row++)
            for (int col = 0; col < 3; col++)
                Crates.Add(World.AddBox(new(8.7f + col * .9f, .4f + row * .8f), new(.89f, .8f), .55f));
        Crates.Add(World.AddBox(new(9.6f, 1.77f), new(3.2f, .34f), .65f));
        Targets[0] = World.AddBox(new(9.6f, 2.54f), new(1.2f), .38f);

        for (int i = 0; i < 4; i++)
            Crates.Add(World.AddBox(new(13 + i * 1.3f, .45f), new(1.28f, .9f), .6f));
        Crates.Add(World.AddPolygon(new(13, .9f), [new(-.62f, 0), new(.62f, 0), new(-.43f, 1.05f)], .42f));
        Crates.Add(World.AddHull(new(15.6f, .9f), [new(-.7f, 0), new(.46f, .85f), new(0, .3f), new(.7f, 0), new(-.32f, 1)], .55f));

        var beam = World.AddBox(new(16.6f, 9.2f), new(9.2f, .36f), 0);
        Stands.Add(beam);
        var end = Chain(beam, 14, 5);
        Targets[1] = World.AddBox(end.Position - new Vector2(0, .94f), new(1.2f), .38f);
        World.AddPivot(end, Targets[1], end.Position - new Vector2(0, .34f));

        SpringTop = Chain(beam, 19.2f, 2);
        Targets[2] = World.AddBox(SpringTop.Position - new Vector2(0, 5.35f), new(1.2f), .38f);
        World.AddSpring(SpringTop, Targets[2], 5.25f, 32, 1.5f);
    }

    private Body Chain(Body beam, float x, int length)
    {
        Body previous = beam;
        Vector2 anchor = new(x, beam.Position.Y - beam.HalfSize.Y);
        for (int i = 0; i < length; i++)
        {
            var link = World.AddBox(anchor - new Vector2(0, .34f), new(.14f, .60f), .14f);
            World.AddPivot(previous, link, anchor);
            Links.Add(link);
            previous = link;
            anchor.Y -= .68f;
        }
        return previous;
    }

    public float LastTurnFraction { get; private set; } = 1;

    public void DispatchParcel(bool delayed)
    {
        if (Relay is not { Attempted: false } relay || Finished) return;
        relay.Dispatch(delayed);
        if (relay.Delivered) Score++;
    }

    public void PrepareParcelDock()
    {
        if (Relay is { Attempted: true } relay && !Finished) relay.Prepare(Score);
    }

    public void TurnSignal(bool clockwise)
    {
        if (Level != RangeLevel.SignalWorks || Finished) return;
        var arm = Targets[Score];
        arm.Angle = 0;
        float quarterTurns = Score == 2 && !clockwise ? -3 : clockwise ? -1 : 1;
        arm.AngularVelocity = quarterTurns * MathF.PI / (2 * Tick);
        World.Step(Tick);
        arm.AngularVelocity = 0;
        LastTurnFraction = arm.MotionFraction;
        if (LastTurnFraction == 1) Hits[Score++] = true;
    }

    private sealed record ShotCheckpoint(World World, WorldRemap Map, bool[] Hits, Body?[] Arrows,
        int Score, int Shots, float Elapsed);
    private ShotCheckpoint? checkpoint;
    public bool CanRewind => checkpoint != null;

    public bool RewindShot()
    {
        if (checkpoint is not { } last) return false;
        World = last.World;
        for (int i = 0; i < Stands.Count; i++) Stands[i] = last.Map.Resolve(Stands[i]);
        for (int i = 0; i < Targets.Length; i++) Targets[i] = last.Map.Resolve(Targets[i]);
        last.Hits.CopyTo(Hits,0);
        last.Arrows.CopyTo(Arrows,0);
        Score = last.Score;
        Shots = last.Shots;
        elapsed = last.Elapsed;
        checkpoint = null;
        return true;
    }

    public void Shoot(Vector2 velocity)
    {
        if (Yard != null || Dock != null || Level is RangeLevel.SignalWorks or RangeLevel.ParcelRelay || Finished || Cart is { Started: true } || Shots == Arrows.Length) return;
        if (Level == RangeLevel.Siege)
        {
            var saved = World.Fork(out var map);
            var projectiles = Array.ConvertAll(Arrows, a => a == null ? null : map.Resolve(a));
            checkpoint = new(saved,map,(bool[])Hits.Clone(),projectiles,Score,Shots,elapsed);
        }
        PassedScanner = false;
        ClippedGate = false;
        GateTrace = null;
        var arrow = UsesStones
            ? World.AddCircle(Bow, Level == RangeLevel.Bank ? BankRadius : .32f, 1.6f)
            : World.AddBox(Bow, new(.95f, .09f), .22f);
        if (UsesStones) arrow.Restitution = .45f;
        if (Level == RangeLevel.Bank) { arrow.Restitution = 1; arrow.Friction = 0; }
        arrow.EnableSensorEvents = Level is RangeLevel.Switchyard or RangeLevel.Cart or RangeLevel.Needle;
        arrow.Angle = MathF.Atan2(velocity.Y, velocity.X);
        var launchVelocity = Level == RangeLevel.Needle ? 96 * velocity : velocity;
        arrow.ApplyLinearImpulseToCenter(arrow.Mass * launchVelocity);
        Arrows[Shots++] = arrow;
        elapsed = 0;
    }

    public void Step()
    {
        if (Yard != null) { Yard.Step(); return; }
        if (Dock != null)
        {
            Dock.Tick(Tick);
            Score = Dock.Stage;
            return;
        }
        if (Level is RangeLevel.SignalWorks or RangeLevel.ParcelRelay) return;
        // Four substeps per 60 Hz frame keep arrows from crossing a target between tests.
        if ((Level is RangeLevel.Quarry or RangeLevel.Cart) && Finished) return;
        Cart?.AdvanceTrolley(Tick);
        World.Step(Tick, Level is RangeLevel.Switchyard or RangeLevel.Cart ? 8 : 1);
        if (GateSensor is { } sensor)
            foreach (var crossing in World.SensorCrossings)
                if (crossing.Sensor == sensor && !crossing.Entering) PassedScanner = true;
        elapsed += Tick;
        for (int i = 0; i < Shots; i++)
            if (Arrows[i] is { } spent && (spent.Position.X > 26 || spent.Position.X < -2 || spent.Position.Y < -2))
            {
                World.RemoveBody(spent);
                Arrows[i] = null;
            }
        if (Cart is { } cart)
        {
            if (!cart.Started)
                foreach (var entry in World.SensorBeginEvents)
                    if (entry.Sensor == cart.Signal && Array.IndexOf(Arrows, entry.Visitor) >= 0)
                    {
                        cart.Start();
                        elapsed = 0;
                    }
            cart.CheckBumper(World);
            while (cart.Started && Score < CartRun.Flags.Length && cart.Chassis.Position.X >= CartRun.Flags[Score])
                Score++;
            return;
        }
        if (Level == RangeLevel.Switchyard)
        {
            foreach (var entry in World.SensorBeginEvents)
            {
                int i = Array.IndexOf(Targets, entry.Sensor);
                if (i != Score) continue;
                Hits[i] = true;
                Score++;
                GateMotors[i].MotorSpeed = 48;
            }
            return;
        }
        if (Level == RangeLevel.Needle)
        {
            for (int i = 0; i < Shots; i++)
            {
                if (Arrows[i] is not { } stone) continue;
                // Remember the clipped step before the next tick publishes its contact.
                if (stone.MotionFraction < 1)
                    needleSweeps[i] = (stone.Position, stone.Position + (1 - stone.MotionFraction) * Tick * stone.Velocity);
                if (World.Touching(stone, Stands[0]) || World.Touching(stone, Stands[1]))
                {
                    ClippedGate = true;
                    GateTrace = needleSweeps[i];
                }
                else
                {
                    int target = -1;
                    for (int j = 0; j < Targets.Length; j++)
                        if (World.Touching(stone, Targets[j])) { target = j; break; }
                    if (target < 0) continue;
                    if (!Hits[target]) { Hits[target] = true; Score++; }
                }
                World.RemoveBody(stone);
                Arrows[i] = null;
            }
            return;
        }
        if (Level == RangeLevel.Bank)
        {
            for (int i = 0; i < Shots; i++)
            {
                if (Arrows[i] is not { } stone) continue;
                banked[i] |= World.Touching(stone, Stands[0]);
                if (!banked[i]) continue;
                for (int j = 0; j < Targets.Length; j++)
                {
                    if (Hits[j] || !World.Touching(stone, Targets[j])) continue;
                    Hits[j] = true;
                    Score++;
                    World.RemoveBody(stone);
                    Arrows[i] = null;
                    break;
                }
            }
            return;
        }
        if (UsesStones)
        {
            if (Level == RangeLevel.Quarry && Shots > 0)
                for (int i = 0; i < Crates.Count; i++)
                    if (Vector2.DistanceSquared(Crates[i].Position, protectedOrigins[i]) > .09f)
                    {
                        QuarryDisturbed = true;
                        return;
                    }
            for (int i = 0; i < Targets.Length; i++)
            {
                var block = Targets[i];
                if (Shots > 0 && !Hits[i] && (MathF.Abs(block.Position.X - TowerX) >= 1.2f || MathF.Abs(block.Angle) >= .65f))
                {
                    Hits[i] = true;
                    Score++;
                }
            }
            return;
        }
        for (int i = 0; i < Shots; i++)
            for (int j = 0; j < Targets.Length; j++)
                if (!Hits[j] && Arrows[i] is { } arrow && World.Touching(arrow, Targets[j]))
                {
                    Hits[j] = true;
                    Score++;
                }
    }
}
