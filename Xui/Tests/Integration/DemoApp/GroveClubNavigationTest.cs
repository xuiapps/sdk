using Xui.Apps.DemoApp;
using Xui.Runtime.Test;

namespace Xui.Tests.Integration.DemoApp;

public class GroveClubNavigationTest
{
    [Theory, MemberData(nameof(IntegrationRuntimeVariants.All), MemberType = typeof(IntegrationRuntimeVariants))]
    public void ScanBuyAndSpend(TestRuntimeVariant variant)
    {
        using var app = IntegrationRuntimeVariants.CreateApp<Application, MainWindow>((1280,860), variant,
            Path.Combine(Path.GetTempPath(),"xui-grove-tests","Tests.cs"),nameof(ScanBuyAndSpend));
        app.Run(() =>
        {
            app.Prepare();
            app.Tap("GroveClub");
            app.Tap("Grove.Barcode");
            app.Tap("Grove.ChooseOffer");
            app.Tap("Grove.Offer.Orange.90");
            app.Tap("Grove.Confirm");
            app.RequireView("Grove.Tab.Rewards","opening the rewards list after collecting points");
            app.Tap("Grove.Tab.Rewards");
            app.Tap("Grove.Reward.Coffee.180");
            app.Tap("Grove.Confirm");
            app.Tap("Grove.Reward.Coffee.180");
            app.Tap("Grove.Confirm");
            app.Tap("Grove.Tab.Card");
            app.Tap("Grove.Profile");
            app.Tap("Grove.Member.1");
            app.RequireView("Grove.Barcode","checking that the second member has a card");
        });
    }
}
