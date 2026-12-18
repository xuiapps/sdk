namespace Xui.Apps.DemoApp.Pages.Asteroids;

public enum FlightPhase { Hangar, Flying, Lost }
public enum Mount { Pulse, Fork, Lance, Sentinel, Shield }
public enum Contact { Rock, Moth, Ray, Bolt, Missile, Shot, Salvage, Overdrive, Spark }

public sealed class Blip(Contact kind, float x, float y)
{
    public readonly Contact Kind = kind;
    public float Origin { get; internal set; } = x;
    public float X = x, Y = y, VX, VY, Age, Phase, FireIn;
    public int Health = 1;
}

// All distances are in arcade pixels. The view advances the simulation at 60 Hz.
public sealed class Flight
{
    private readonly Random random;
    private readonly List<Blip> objects = [];
    private readonly HashSet<Mount> inventory = [Mount.Pulse, Mount.Fork, Mount.Sentinel];
    private float waveIn, fireIn, interceptIn, immunity, sectorTime;
    public Flight(int? seed = null) => random = seed.HasValue ? new(seed.Value) : new();
    public IReadOnlyList<Blip> Objects => objects;
    public FlightPhase Phase { get; private set; }
    public Mount Primary { get; private set; } = Mount.Pulse;
    public Mount? Utility { get; private set; } = Mount.Sentinel;
    public int Credits { get; private set; } = 4;
    public int Sector { get; private set; }
    public int Score { get; private set; }
    public int Hull { get; private set; } = 5;
    public int Ammo { get; private set; } = 100;
    public float Fuel { get; private set; } = 100;
    public float Boost { get; private set; }
    public float Distance { get; private set; }
    public float X { get; private set; } = 150;
    public float Y { get; private set; } = 288;
    public float TargetX = 150, TargetY = 288;
    public float Width { get; private set; } = 300;
    public float Height { get; private set; } = 360;

    // Keep sprites and collision radii in square arcade pixels. On rotation
    // preserve each object's relative position, including enemy wave origins.
    internal void Resize(float width, float height)
    {
        if (width == Width && height == Height) return;
        float sx = width / Width, sy = height / Height;
        X *= sx;
        Y *= sy;
        TargetX *= sx;
        TargetY *= sy;
        foreach (var b in objects)
        {
            b.X *= sx;
            b.Origin *= sx;
            b.Y *= sy;
        }
        Width = width;
        Height = height;
        Y = Math.Clamp(Y, 40, Height - 20);
        X = Math.Clamp(X, Wall(Y, false) + 10, Width - Wall(Y, true) - 10);
        TargetX = Math.Clamp(TargetX, 0, Width);
        TargetY = Math.Clamp(TargetY, 40, Height - 20);
    }

    public bool Beacon => sectorTime >= 18;
    public float DockX => Sector % 2 == 1 ? 57 : Width - 57;
    public float DockY => Math.Min(260, 50 + (sectorTime - 18) * 55) * Height / 360;
    public bool Flash => immunity > 0 && (int)(immunity * 10) % 2 == 1;
    public bool Owns(Mount mount) => inventory.Contains(mount);
    public static int Price(Mount mount) => mount == Mount.Lance ? 6 : 4;
    public bool Equipped(Mount m) => Primary == m || Utility == m;

    public void Fit(Mount mount)
    {
        if (Phase != FlightPhase.Hangar) return;
        if (!Owns(mount))
        {
            if (Credits < Price(mount)) return;
            Credits -= Price(mount);
            inventory.Add(mount);
        }
        if (mount is Mount.Shield or Mount.Sentinel)
            Utility = Utility == mount ? null : mount;
        else Primary = mount;
    }

    public void Launch()
    {
        if (Phase != FlightPhase.Hangar) return;
        Phase = FlightPhase.Flying;
        Sector++;
        sectorTime = waveIn = fireIn = interceptIn = 0;
        TargetX = X = Width / 2;
        TargetY = Y = Height * .8f;
    }

    public float Wall(float y, bool right)
    {
        float t = (Distance - y) / 53;
        return 17 + 7 * MathF.Sin(t + (right ? 2 : 0)) + 4 * MathF.Cos(t * 2.3f);
    }

    public void Step(float dt)
    {
        if (Phase != FlightPhase.Flying) return;
        sectorTime += dt;
        Distance += 46 * dt;
        Fuel -= 3 * dt;
        Boost = Math.Max(0, Boost - dt);
        immunity -= dt;
        X += Math.Clamp(TargetX - X, -185 * dt, 185 * dt);
        Y += Math.Clamp(TargetY - Y, -185 * dt, 185 * dt);
        Y = Math.Clamp(Y, 40, Height - 20);
        float left = Wall(Y, false) + 10, right = Width - 10 - Wall(Y, true);
        if (X < left || X > right) { X = Math.Clamp(X, left, right); Hit(); }
        if (Hull <= 0 || Fuel <= 0) { Phase = FlightPhase.Lost; return; }
        if (Beacon && Near(X, Y, DockX, DockY, 20))
        {
            Phase = FlightPhase.Hangar;
            objects.Clear();
            Fuel = Ammo = 100;
            Hull = 5;
            Boost = 0;
            Credits += 3;
            return;
        }
        if (!Beacon && (waveIn -= dt) <= 0) SpawnWave();
        if ((fireIn -= dt) <= 0 && Ammo > 0) Fire();
        if (Utility == Mount.Sentinel && (interceptIn -= dt) <= 0) Intercept();

        // Spawns during a tick start moving on the following tick.
        for (int i = objects.Count - 1; i >= 0; i--)
        {
            var b = objects[i];
            if (b.Health <= 0) continue;
            b.Age += dt;
            b.X += b.VX * dt;
            b.Y += b.VY * dt;
            switch (b.Kind)
            {
                case Contact.Moth or Contact.Ray:
                    b.X = b.Origin + MathF.Sin(b.Age * (b.Kind == Contact.Moth ? 2 : 3) + b.Phase) * 23;
                    if ((b.FireIn -= dt) <= 0 && b.Y < Y - 20)
                    {
                        b.FireIn = 2.7f;
                        float dx = X - b.X, dy = Y - b.Y;
                        float speed = b.Kind == Contact.Ray ? 80 : 62;
                        float k = speed / MathF.Sqrt(dx * dx + dy * dy);
                        objects.Add(new(b.Kind == Contact.Ray ? Contact.Missile : Contact.Bolt, b.X, b.Y) { VX = dx * k, VY = dy * k });
                    }
                    goto case Contact.Rock;
                case Contact.Rock:
                case Contact.Missile or Contact.Bolt:
                    if (Near(X, Y, b.X, b.Y, 10)) { Hit(); b.Health = 0; }
                    break;
                case Contact.Shot:
                    foreach (var target in objects)
                    {
                        if (target.Health <= 0 || target.Kind is not (Contact.Rock or Contact.Moth or Contact.Ray)
                            || !Near(b.X, b.Y, target.X, target.Y, 9)) continue;
                        b.Health = 0;
                        target.Health -= Primary == Mount.Lance ? 3 : 1;
                        if (target.Health <= 0)
                        {
                            Score += 10;
                            Credits++;
                            objects.Add(new(Contact.Spark, target.X, target.Y));
                            if (random.Next(3) == 0)
                                objects.Add(new(random.Next(2) == 0 ? Contact.Overdrive : Contact.Salvage, target.X, target.Y) { VY = 40 });
                        }
                        break;
                    }
                    break;
                case Contact.Salvage or Contact.Overdrive:
                    if (Near(X, Y, b.X, b.Y, 15))
                    {
                        if (b.Kind == Contact.Overdrive) Boost = 5;
                        else Ammo = Math.Min(100, Ammo + 18);
                        b.Health = 0;
                    }
                    break;
                case Contact.Spark:
                    if (b.Age > .24f) b.Health = 0;
                    break;
            }
        }
        objects.RemoveAll(b => b.Health <= 0 || b.Y > Height + 12 || b.Y < -65 || b.X < 0 || b.X > Width);
        if (Hull <= 0) Phase = FlightPhase.Lost;
    }

    private void Hit()
    {
        if (immunity > 0) return;
        Hull--;
        immunity = Utility == Mount.Shield ? 3 : 1;
    }

    private void Fire()
    {
        Ammo--;
        fireIn = (Primary == Mount.Lance ? .48f : .32f) / (Boost > 0 ? 2 : 1);
        if (Primary == Mount.Fork)
        {
            objects.Add(new(Contact.Shot, X - 8, Y - 6) { VX = -24, VY = -172 });
            objects.Add(new(Contact.Shot, X + 8, Y - 6) { VX = 24, VY = -172 });
        }
        else objects.Add(new(Contact.Shot, X, Y - 12) { VY = -210 });
    }

    private void Intercept()
    {
        Blip? nearest = null;
        float best = 64 * 64;
        foreach (var b in objects)
        {
            if (b.Health <= 0 || b.Kind is not (Contact.Missile or Contact.Bolt)) continue;
            float dx = X - b.X, dy = Y - b.Y, d = dx * dx + dy * dy;
            if (dx * b.VX + dy * b.VY <= 0 || d >= best) continue;
            nearest = b;
            best = d;
        }
        if (nearest is null) return;
        nearest.Health = 0;
        objects.Add(new(Contact.Spark, nearest.X, nearest.Y));
        interceptIn = .65f;
    }

    private void SpawnWave()
    {
        waveIn = Math.Max(.85f, 1.8f - Sector * .07f);
        float x = random.Next(58, (int)Width - 58);
        if (random.Next(3) == 0)
            objects.Add(new(Contact.Rock, x, -12) { VY = random.Next(44, 64), Health = 2 });
        else
        {
            var kind = random.Next(2) == 0 ? Contact.Moth : Contact.Ray;
            float phase = random.NextSingle() * 6;
            int count = random.Next(2, 4);
            for (int i = 0; i < count; i++)
                objects.Add(new(kind, x + (i - 1) * 14, -10 - 16 * i)
                    { Phase = phase + .6f * i, VY = 38 + Math.Min(Sector, 12), FireIn = 1.7f + .5f * i });
        }
    }

    private static bool Near(float x, float y, float otherX, float otherY, float radius) =>
        (x - otherX) * (x - otherX) + (y - otherY) * (y - otherY) < radius * radius;
}
