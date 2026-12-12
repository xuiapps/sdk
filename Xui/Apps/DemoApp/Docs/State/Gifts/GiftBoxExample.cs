using Xui.Core.Canvas;
using Xui.Core.UI;
using Xui.ToolKit.UI.Controllers;
using Xui.ToolKit.UI.Widgets;

namespace Xui.Apps.DemoApp.Docs.State.Gifts;

internal sealed class GiftHeading : Label
{
    public GiftHeading()
    {
        FontWeight = FontWeight.SemiBold;
        Margin = (10, 0, 8, 0);
        TextColor = new Color(0x30213EFF);
    }
}

public sealed partial class GiftPage : ViewController
{
    [Import] public GiftBox Box { get; private set; } = null!;
    [AutoRebind]
    protected override View Template() => Box.Preview
        ? new RecipientPanel()
        : (View)new VerticalStack { Content = [new GiftHeading { Text = "Gift box builder", FontSize = 30 },
            new GiftColumns { Content = [new PackingPanel(), new ShelfPanel()] }] };
}

internal sealed partial class PackingPanel : ViewController
{
    [Import] public GiftBox Box { get; private set; } = null!;
    [AutoRebind]
    protected override View Template() => new VerticalStack
    {
        Content = [
            new GiftHeading { Text = "Your box", FontSize = 22 },
            new HorizontalStack { Content = [
                new Button { Id = "Gift.Letterbox", Text = "Letterbox · 4", Margin = 2,
                    Variant = Box.Letterbox ? ButtonVariant.Filled : ButtonVariant.Outline, Clicked = () => Box.SetBox(true) },
                new Button { Id = "Gift.Keepsake", Text = "Keepsake · 6", Margin = 2,
                    Variant = Box.Letterbox ? ButtonVariant.Outline : ButtonVariant.Filled, Clicked = () => Box.SetBox(false) }
            ] },
            new TrayPanel(),
            .. Box.Conflicts.Select(g => new Border { [Key] = g, Margin = (8, 0), Padding = 8, CornerRadius = 8, BackgroundColor = GiftArt.Peach, Content = new VerticalStack { Content = [
                new Label { Text = GiftBox.Name(g) + " · " + Box.Problem(g), FontSize = 14 },
                new HorizontalStack { Content = [
                    g == Gift.Jar && Box.CanSwap(g, Gift.Matches)
                        ? new Button { Id = "Gift.Slim", Text = "Swap for slim matches", Clicked = () => Box.Swap(g, Gift.Matches) } : (View)new View(),
                    new Button { Text = "Leave it out", Variant = ButtonVariant.Outline, Clicked = () => Box.Remove(g) }
                ] }
            ] } }),
            Box.Editing is { } editing
                ? new Button { Text = "Remove " + GiftBox.Name(editing), Clicked = () => Box.Remove(editing) } : (View)new View(),
            Box.Picking ? new VerticalStack { Content = [
                new GiftHeading { Text = "Choose a gift", FontSize = 16 },
                .. Box.Shelf.Where(g => Box.Known(g) && Box.Restriction(g) == null && Box.CanAdd(g)).Select(g =>
                    new Button { [Key] = g, Text = GiftBox.Name(g), Clicked = () => Box.Offer(g) }),
                new Button { Text = "Cancel", Variant = ButtonVariant.Text, Clicked = Box.Cancel }
            ] } : (View)new View(),
            new GiftHeading { Text = "Gift note", FontSize = 16 }, new GiftNote { Id = "Gift.Note", Model = Box },
            Box.Ready
                ? new Button { Id = "Gift.Preview", Margin = (0, 10), Text = "Preview gift", Clicked = Box.ShowPreview }
                : (View)new View()
        ]
    };
}

internal sealed class GiftNote : TextBox
{
    private GiftBox? model;
    public GiftBox? Model
    {
        get => model;
        set { model = value; Text = value?.Note ?? ""; }
    }
    public GiftNote()
    {
        FontFamily = "Inter";
        Editor.Changed += _ => { if (model != null) model.Note = Text; };
    }
}

internal sealed partial class ShelfPanel : ViewController
{
    [Import] public GiftBox Box { get; private set; } = null!;
    [AutoRebind]
    protected override View Template() => new VerticalStack { Content = [
        new GiftHeading { Text = "Gift shelves", FontSize = 22 },
        new HorizontalStack { Content = [
            .. Enum.GetValues<GiftTheme>().Select(t => new Button { [Key] = t, Id = "Gift.Theme." + t,
                Text = GiftBox.Name(t), Margin = 1, FontSize = 12,
                Variant = Box.Themes.Contains(t) ? ButtonVariant.Filled : ButtonVariant.Outline,
                Clicked = () => Box.ChooseTheme(t) })
        ] },
        Box.Themes.Count() < 2 ? new Label { Text = "Choose two themes to preview your gift.", Margin = 4 } : (View)new View(),
        Box.IncomingTheme is { } theme ? new VerticalStack { Content = [
            new GiftHeading { Text = "Make room for " + GiftBox.Name(theme), FontSize = 16 },
            .. Box.Themes.Select(t => new Button { [Key] = t, Text = "Replace " + GiftBox.Name(t),
                Id = "Gift.Replace." + t, Clicked = () => Box.ReplaceTheme(t) }),
            new Button { Text = "Cancel", Variant = ButtonVariant.Text, Clicked = Box.Cancel }
        ] } : (View)new View(),
        Box.SwapIn is { } next ? new VerticalStack { Content = [
            new GiftHeading { Text = "Swap in " + GiftBox.Name(next), FontSize = 16 },
            .. Box.Packed.Where(old => Box.CanSwap(old, next)).Select(old => new Button { [Key] = old,
                Text = "Replace " + GiftBox.Name(old), Clicked = () => Box.Swap(old, next) }),
            new Button { Text = "Cancel", Variant = ButtonVariant.Text, Clicked = Box.Cancel }
        ] } : (View)new View(),
        .. Box.Shelf.Where(Box.Known).Select(g => new GiftTile { [Key] = g, Item = g, Id = "Gift.Shelf." + g,
            Caption = Box.ShelfAction(g),
            Detail = GiftBox.Catalog[g].Requires.Length == 0 ? GiftBox.Name(GiftBox.Catalog[g].Theme) : "Unlocked by " + GiftBox.Recipe(g),
            Available = Box.CanOffer(g), Clicked = () => Box.Offer(g) }),
        .. Box.Shelf.Where(g => !Box.Known(g)).Select(g => new Label { [Key] = g,
            Text = GiftBox.Name(g) + " · needs " + GiftBox.Recipe(g), FontSize = 13, Margin = (6, 4) })
    ] };
}

internal sealed partial class TrayPanel : ViewController
{
    [Import] public GiftBox Box { get; private set; } = null!;
    [AutoRebind]
    protected override View Template() => new GiftTray { Capacity = Box.Capacity, Content = [
        .. GiftBox.Place(Box.Packed).Where(p => p.Slot < Box.Capacity).Select(p => new GiftTile { [Key] = p.Gift,
            Slot = p.Slot, Item = p.Gift, Compact = true, Available = !Box.Preview, Conflict = Box.Restriction(p.Gift) != null,
            Id = "Gift.Packed." + p.Gift, Clicked = () => Box.Edit(p.Gift) }),
        !Box.Preview && GiftBox.Place(Box.Packed.Append(Gift.Pencil)).Last().Slot < Box.Capacity
            ? new GiftTile { Slot = GiftBox.Place(Box.Packed.Append(Gift.Pencil)).Last().Slot, Compact = true,
                Text = "Choose gift", Id = "Gift.Empty", Clicked = Box.Pick } : (View)new View()
    ] };
}

internal sealed partial class RecipientPanel : ViewController
{
    [Import] public GiftBox Box { get; private set; } = null!;
    [AutoRebind]
    protected override View Template() => new VerticalStack { Content = [
        new GiftHeading { Text = "Your gift", FontSize = 28 },
        Box.Open ? new TrayPanel() : (View)new WrappedGift(),
        new Label { Text = Box.Note, FontSize = 17, Margin = 8 },
        !Box.Open ? new Button { Id = "Gift.Open", Text = "Open gift", Clicked = Box.OpenLid } : (View)new View(),
        new Button { Id = "Gift.Resume", Text = "Back to packing", Variant = ButtonVariant.Outline, Clicked = Box.Resume }
    ] };
}
