using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.Archery;

// Terrain vertices run left to right in world metres. Bay limits apply to the cargo centre.
internal sealed record DeliveryJob(RangeLevel Level, string Name, string Brief, string Dock,
    Vector2[] Terrain, float Spawn, float BayLeft, float BayRight,
    bool HighShelf, float Mass, uint Paint, float? StopX = null, float ScannerX = 0)
{
    internal static readonly DeliveryJob[] Shifts =
    [
        new(RangeLevel.LoadingRamp, "Ramp delivery", "Take the timber uphill. Lower the fork in the striped bay.", "LUMBER",
            [new(8,0), new(14,1.2f), new(23,1.2f)], 4,17,21,false,.75f,0xC78543FF),
        new(RangeLevel.ColdStore, "Cold storage", "Cross the hump. Lift high at the freezer.", "COLD STORE",
            [new(7,0), new(11,.68f), new(12,.68f), new(14,.46f), new(23,.46f)], 3,15,18,true,.7f,0x519EA6FF),
        new(RangeLevel.ReturnLoad, "Return freight", "Reverse downhill with the returns. Park low at dispatch.", "DISPATCH",
            [new(9,0), new(16,1.1f), new(23,1.1f)], 18,4,7,false,.85f,0xAE665AFF),
        new(RangeLevel.PrintWorks, "Paper run", "Climb both ramps. Park high on the narrow rack.", "PRESS",
            [new(6,0), new(10,.76f), new(13,.76f), new(17,1.5f), new(23,1.5f)], 3,18,19.5f,true,.95f,0x9E835CFF),
        new(RangeLevel.Ferry, "Ferry landing", "Back over the gangway crest. Lower the chest at the pier.", "PIER 04",
            [new(7,0), new(13,1.1f), new(14,1.1f), new(16,.88f), new(23,.88f)], 18,4,6,false,.75f,0x4C8E83FF),
        new(RangeLevel.Foundry, "Iron haul", "Stop before the red line for the tug. Park low at the furnace.", "FOUNDRY",
            [new(7,0), new(10,.55f), new(13,.55f), new(18,1.5f), new(23,1.5f)], 3,19,21,false,1.65f,0x93644DFF,12),
        new(RangeLevel.Glassworks, "Glass return", "Reverse to the red line. Wait for green, then scan and park high.", "GLASS",
            [new(7,0), new(11,.8f), new(14,1.3f), new(23,1.3f)], 18,4,5.6f,true,.6f,0x799FADFF,13,9),
        new(RangeLevel.LastTrain, "Last train", "Stop with forks low before red. On green, lift to scan and park high.", "RAIL MAIL",
            [new(10,0), new(14,.8f), new(15,.8f), new(19,1.6f), new(23,1.6f)], 3,19,21,true,1.05f,0xBA6862FF,9,14)
    ];

    internal bool NeedsScan => ScannerX > 0;
    internal bool Reverse => Spawn > BayRight;
    internal float BayHeight => HeightAt(BayLeft);

    internal float HeightAt(float x)
    {
        if (x <= Terrain[0].X) return 0;
        for (int i = 1; i < Terrain.Length; i++)
        {
            var a = Terrain[i-1];
            var b = Terrain[i];
            if (x <= b.X) return a.Y + (b.Y-a.Y) * (x-a.X) / (b.X-a.X);
        }
        return Terrain[^1].Y;
    }
}
