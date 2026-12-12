using System.ComponentModel;

namespace Xui.Apps.DemoApp.Docs.State.Gifts;

public enum GiftTheme { QuietEvening, PaperTrail, TeaBreak }
public enum Gift { Candle, Mask, Socks, Jar, Story, Notebook, Pencil, Postcards, Stamps, Prompts, Tea, Biscuits, Honey, Infuser, Cards, Matches }

public sealed record GiftSpec(string Name, GiftTheme Theme, Gift[] Requires, bool Tall = false, int Spaces = 1);

/// <summary>One draft shared by the packing tray, shelves and recipient preview.</summary>
public sealed class GiftBox : INotifyPropertyChanged
{
    public static readonly IReadOnlyDictionary<Gift, GiftSpec> Catalog = new Dictionary<Gift, GiftSpec>
    {
        [Gift.Candle] = new("Candle tin", GiftTheme.QuietEvening, []),
        [Gift.Mask] = new("Sleep mask", GiftTheme.QuietEvening, []),
        [Gift.Socks] = new("Rolled socks", GiftTheme.QuietEvening, [], Tall: true),
        [Gift.Jar] = new("Glass match jar", GiftTheme.QuietEvening, [Gift.Candle], Tall: true),
        [Gift.Story] = new("Story booklet", GiftTheme.QuietEvening, [Gift.Mask, Gift.Tea]),
        [Gift.Notebook] = new("Pocket notebook", GiftTheme.PaperTrail, []),
        [Gift.Pencil] = new("Pencil set", GiftTheme.PaperTrail, []),
        [Gift.Postcards] = new("Postcards", GiftTheme.PaperTrail, []),
        [Gift.Stamps] = new("Illustrated stamps", GiftTheme.PaperTrail, [Gift.Postcards]),
        [Gift.Prompts] = new("Writing prompt deck", GiftTheme.PaperTrail, [Gift.Candle, Gift.Notebook]),
        [Gift.Tea] = new("Loose-leaf tea", GiftTheme.TeaBreak, []),
        [Gift.Biscuits] = new("Biscuit pair", GiftTheme.TeaBreak, [], Spaces: 2),
        [Gift.Honey] = new("Honey sticks", GiftTheme.TeaBreak, []),
        [Gift.Infuser] = new("Tea infuser", GiftTheme.TeaBreak, [Gift.Tea]),
        [Gift.Cards] = new("Tasting cards", GiftTheme.TeaBreak, [Gift.Tea, Gift.Notebook]),
        [Gift.Matches] = new("Slim matches", GiftTheme.QuietEvening, [Gift.Candle])
    };

    private readonly List<Gift> packed = [Gift.Candle, Gift.Jar, Gift.Notebook];
    private readonly List<GiftTheme> themes = [GiftTheme.QuietEvening, GiftTheme.PaperTrail];
    private readonly HashSet<Gift> discovered = [];
    public GiftBox() => RefreshDiscoveries();
    public IEnumerable<Gift> Packed => packed;
    public IEnumerable<GiftTheme> Themes => themes;
    public bool Letterbox { get; private set; }
    public int Capacity => Letterbox ? 4 : 6;
    public GiftTheme? IncomingTheme { get; private set; }
    public Gift? SwapIn { get; private set; }
    public Gift? Editing { get; private set; }
    public bool Picking { get; private set; }
    public void Pick() { ResetChoice(); Picking = true; Changed(); }
    public bool Preview { get; private set; }
    public bool Open { get; private set; }
    public string Note { get; set; } = "For your next rainy Sunday";
    public event PropertyChangedEventHandler? PropertyChanged;
    public static string Name(GiftTheme t) => t switch { GiftTheme.PaperTrail => "Paper Trail", GiftTheme.TeaBreak => "Tea Break", _ => "Quiet Evening" };
    public static string Name(Gift g) => Catalog[g].Name;
    public static string Recipe(Gift g) => string.Join(" + ", Catalog[g].Requires.Select(Name));
    public IEnumerable<Gift> Shelf => Catalog.Keys.Where(g => themes.Contains(Catalog[g].Theme) && g != Gift.Matches && !packed.Contains(g))
        .OrderByDescending(g => discovered.Contains(g) && Catalog[g].Requires.Length > 0);
    public bool Known(Gift g) => discovered.Contains(g);
    public string? Restriction(Gift g)
    {
        var spec = Catalog[g];
        if (!themes.Contains(spec.Theme)) return $"Choose {Name(spec.Theme)}";
        if (Letterbox && spec.Tall) return "Too tall for Letterbox";
        if (!spec.Requires.All(packed.Contains)) return $"Needs {Recipe(g)}";
        return null;
    }

    // Lay wide gifts across a complete pair. An unfillable half-row stays empty.
    public static IEnumerable<(int Slot, Gift Gift)> Place(IEnumerable<Gift> gifts)
    {
        int slot = 0;
        foreach (var gift in gifts)
        {
            int width = Catalog[gift].Spaces;
            if (width == 2 && slot % 2 == 1) slot++;
            yield return (slot, gift);
            slot += width;
        }
    }

    private bool Fits(IEnumerable<Gift> gifts) => Place(gifts).All(p => p.Slot + Catalog[p.Gift].Spaces <= Capacity);
    public bool Ready => themes.Count == 2 && packed.Count > 0 && !Conflicts.Any();
    public string ShelfAction(Gift g) => Restriction(g) ??
        (CanAdd(g) ? "Add to box" : packed.Any(old => CanSwap(old, g)) ? "Swap into box" : "Remove a gift for space");
    public bool CanOffer(Gift g) => Restriction(g) == null && (CanAdd(g) || packed.Any(old => CanSwap(old, g)));
    public bool CanAdd(Gift g) => Fits(packed.Append(g));
    public IEnumerable<Gift> Conflicts => Place(packed).Where(p => Restriction(p.Gift) != null || p.Slot + Catalog[p.Gift].Spaces > Capacity).Select(p => p.Gift);
    public string Problem(Gift g) => Restriction(g) ?? "Outside the smaller box";
    public void SetBox(bool shallow) { Letterbox = shallow; ResetChoice(); Changed(); }
    public void ChooseTheme(GiftTheme theme)
    {
        var pending = IncomingTheme;
        ResetChoice();
        if (themes.Contains(theme)) themes.Remove(theme);
        else if (themes.Count < 2) themes.Add(theme);
        else if (pending != theme) IncomingTheme = theme;
        Changed();
    }
    public void ReplaceTheme(GiftTheme old)
    {
        if (IncomingTheme is not { } next || !themes.Contains(old)) return;
        themes[themes.IndexOf(old)] = next;
        ResetChoice(); Changed();
    }
    public void Edit(Gift g)
    {
        if (Preview || !packed.Contains(g)) return;
        var previous = Editing;
        ResetChoice();
        if (previous != g) Editing = g;
        Changed();
    }
    public void Cancel() { ResetChoice(); Changed(); }
    public void Remove(Gift g) { packed.Remove(g); ResetChoice(); Changed(); }
    public void Offer(Gift g)
    {
        if (!Known(g) || Restriction(g) != null || packed.Contains(g)) return;
        ResetChoice();
        if (CanAdd(g)) packed.Add(g);
        else if (packed.Any(old => CanSwap(old, g))) SwapIn = g;
        Changed();
    }
    public bool CanSwap(Gift old, Gift next)
    {
        var after = packed.Select(g => g == old ? next : g).ToArray();
        return packed.Contains(old) && !packed.Contains(next) && Fits(after) && Catalog[next].Requires.All(after.Contains) && Restriction(next) == null;
    }
    public void Swap(Gift old, Gift next)
    {
        if (!CanSwap(old, next)) return;
        packed[packed.IndexOf(old)] = next; ResetChoice(); Changed();
    }
    public void ShowPreview() { if (!Ready) return; Preview = true; Open = false; ResetChoice(); Changed(); }
    public void OpenLid() { Open = true; Changed(); }
    public void Resume() { Preview = Open = false; Changed(); }
    private void ResetChoice() { Picking = false; SwapIn = Editing = null; IncomingTheme = null; }
    private void RefreshDiscoveries()
    {
        foreach (var (g, spec) in Catalog)
            if (themes.Contains(spec.Theme) && spec.Requires.All(packed.Contains)) discovered.Add(g);
    }
    private void Changed() { RefreshDiscoveries(); PropertyChanged?.Invoke(this, new(null)); }
}
