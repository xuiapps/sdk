namespace Xui.Apps.DemoApp.Pages.Archery;

// Distances and elevations are in Box2D world metres. Bay limits apply to the cargo centre.
internal sealed record DeliveryJob(RangeLevel Level, string Name, string Brief, string Dock,
    float RampStart, float RampEnd, float Rise, float Spawn, float BayLeft, float BayRight,
    bool HighShelf, float Mass, uint Paint)
{
    internal static readonly DeliveryJob[] Shifts =
    [
        new(RangeLevel.LoadingRamp, "Ramp delivery", "Take the timber uphill. Lower the fork in the striped bay.", "LUMBER", 8,14,1.2f,4,17,21,false,.75f,0xC78543FF),
        new(RangeLevel.ColdStore, "Cold storage", "Carry the ice box up the short ramp. Lift high at the freezer.", "COLD STORE", 9,13,.65f,3,15,18,true,.7f,0x519EA6FF),
        new(RangeLevel.ReturnLoad, "Return freight", "Reverse downhill with the returns. Park low at dispatch.", "DISPATCH", 9,16,1.1f,18,4,7,false,.85f,0xAE665AFF),
        new(RangeLevel.PrintWorks, "Paper run", "Deliver the paper roll to the narrow upper rack. Forks high.", "PRESS", 6,14,1.35f,3,18,19.5f,true,.95f,0x9E835CFF),
        new(RangeLevel.Ferry, "Ferry landing", "Back down the gangway. Lower the sea chest at the pier.", "PIER 04", 8,15,1.25f,18,4,6,false,.75f,0x4C8E83FF),
        new(RangeLevel.Foundry, "Iron haul", "Climb with the heavy casting. Stop low at the furnace.", "FOUNDRY", 7,15,1.5f,3,19,21,false,1.65f,0x93644DFF),
        new(RangeLevel.Glassworks, "Glass return", "Reverse high through inspection. Park high at the glass depot.", "GLASS", 8,16,1.4f,18,4,5.6f,true,.6f,0x799FADFF),
        new(RangeLevel.LastTrain, "Last train", "Carry the mail high through the scanner. Park high at platform eight.", "RAIL MAIL", 6,16,1.6f,3,19,21,true,1.05f,0xBA6862FF)
    ];

    internal bool NeedsScan => Level is RangeLevel.Glassworks or RangeLevel.LastTrain;
    internal float ScannerX => (RampStart + RampEnd) / 2;
    internal bool Reverse => Spawn > RampEnd;
    internal float BayHeight => Reverse ? 0 : Rise;
}
