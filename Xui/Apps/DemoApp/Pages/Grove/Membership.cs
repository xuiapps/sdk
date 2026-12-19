namespace Xui.Apps.DemoApp.Pages.Grove;

internal enum Product { Orange, Coffee, Milk, Bread, Voucher, Pear }

internal sealed record Deal(Product Product, string Name, string Detail, int Points)
{
    internal static readonly Deal[] Offers =
    [
        new(Product.Orange, "Valencia oranges", "1 kg bag  ·  €2.49", 90),
        new(Product.Coffee, "House blend", "Large coffee  ·  €3.90", 160),
        new(Product.Bread, "Country sourdough", "500 g loaf  ·  €3.20", 60),
        new(Product.Milk, "Oat drink", "1 litre  ·  €2.10", 50),
        new(Product.Pear, "Conference pears", "1 kg bag  ·  €2.80", 80)
    ];

    internal static readonly Deal[] Rewards =
    [
        new(Product.Coffee, "Barista coffee", "One regular cup", 180),
        new(Product.Voucher, "€2 market voucher", "On purchases over €10", 400),
        new(Product.Bread, "Bakery pick", "One sourdough loaf", 320),
        new(Product.Orange, "Fresh orange juice", "One 500 ml bottle", 250),
        new(Product.Voucher, "€5 market voucher", "On purchases over €25", 1000)
    ];
}

// Session-only accounts. Spending points never reduces the tier earned by shopping.
internal sealed class Membership(string name, string number, int openingBalance)
{
    internal string Name { get; } = name;
    internal string Number { get; } = MemberBarcode.Complete(number);
    internal int Balance { get; private set; } = openingBalance;
    internal int Earned { get; private set; } = openingBalance;
    internal const int Gold = 1000;
    internal string Tier => Earned >= Gold ? "Gold" : "Silver";
    internal List<(string Description, string Kind, int Points)> History { get; } =
        [("Opening balance", "Demo account", openingBalance)];
    private readonly HashSet<Deal> purchased = [];
    internal IReadOnlySet<Deal> Purchased => purchased;
    internal List<Deal> Vouchers { get; } = [];

    internal void Purchase(Deal offer)
    {
        if (!Deal.Offers.Contains(offer) || !purchased.Add(offer)) return;
        Balance += offer.Points;
        Earned += offer.Points;
        History.Insert(0, (offer.Name, "Purchase bonus", offer.Points));
    }

    internal void Redeem(Deal reward)
    {
        if (!Deal.Rewards.Contains(reward) || Balance < reward.Points || Vouchers.Contains(reward)) return;
        Balance -= reward.Points;
        Vouchers.Add(reward);
        History.Insert(0, (reward.Name, "Reward redeemed", -reward.Points));
    }

    internal void Use(Deal reward)
    {
        if (Vouchers.Remove(reward))
            History.Insert(0, (reward.Name, "Voucher used", 0));
    }
}
