namespace Xui.Apps.DemoApp.Docs.State;

// xui-demo: state/parts
#region PartsExample
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using Xui.Core.UI;
using Xui.ToolKit.UI.Controllers;
using Xui.ToolKit.UI.Widgets;

public sealed partial class PartsExample : ViewController
{
    [Export] public PartsCatalog Catalog { get; } = new();
    protected override View Template() => new PartsList();
}

public sealed class PartsCatalog : INotifyPropertyChanged
{
    public sealed record Part(int Id, string Name);
    public ObservableCollection<Part> Items { get; } = [new(1, "Left spindle"), new(2, "Return spring")];
    public Part? Selected { get; private set; }
    public event PropertyChangedEventHandler? PropertyChanged;
    private int sequence = 2;

    public void Insert() => Items.Insert(0, new(++sequence, $"Shim {sequence}"));
    public void Select(Part? part)
    {
        Selected = part;
        PropertyChanged?.Invoke(this, new(nameof(Selected)));
    }
}

public sealed partial class PartsList : ViewController
{
    [Import] public PartsCatalog Catalog { get; private set; } = null!;

    [AutoRebind]
    protected override View Template() => new VerticalStack
    {
        Content =
        [
            new Button { Text = "Insert part", Clicked = Catalog.Insert },
            new Button { Text = "Move last to first", Clicked = MoveLast },
            .. Catalog.Items.Select(part => new HorizontalStack
            {
                [Key] = part.Id,
                Content =
                [
                    new Button { Text = part.Name, Clicked = () => Catalog.Select(part) },
                    new TextBox { Text = part.Name, MaximumWidth = 160 }
                ]
            }),
            Catalog.Selected is { } selected
                ? new Button { Text = $"Selected: {selected.Name} (clear)", Clicked = ClearSelection }
                : (View)new Label { Text = "Select a part to see its details." }
        ]
    };

    private void ClearSelection() => Catalog.Select(null);
    private void MoveLast()
    {
        if (Catalog.Items.Count > 1) Catalog.Items.Move(Catalog.Items.Count - 1, 0);
    }
}
#endregion
