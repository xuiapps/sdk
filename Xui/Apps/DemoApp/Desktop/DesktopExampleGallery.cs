using Xui.Apps.DemoApp.Pages;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using NFloat = System.Runtime.InteropServices.NFloat;

namespace Xui.Apps.DemoApp.Desktop;

/// <summary>Explicit sample selection and a generously sized live preview for mouse users.</summary>
internal sealed class DesktopExampleGallery : ViewCollection
{
    private readonly IReadOnlyList<(string Name, Func<View> Create)> sections;
    private readonly Func<int, View> create;
    private readonly Dictionary<int, View> retained = new();
    private readonly List<DesktopNavButton> buttons = [];
    private readonly ScrollView menu;
    private View? preview;
    private NFloat menuWidth;
    public int SelectedIndex { get; private set; } = -1;
    public event Action? SelectionChanged;

    public DesktopExampleGallery(IReadOnlyList<(string Name, Func<View> Create)> sections, int selected,
        Func<int, View>? create = null)
    {
        this.sections = sections;
        this.create = create ?? (index => sections[index].Create());
        var stack = new VerticalStack { Margin = 10 };
        stack.Add(new Label { Text = "SAMPLES", FontFamily = "Inter", FontSize = 10,
            TextColor = DesktopStyle.Muted, Margin = (6, 10, 12, 10) });
        for (var i = 0; i < sections.Count; i++)
        {
            var index = i;
            var button = new DesktopNavButton { Id = "DesktopSample." + sections[i].Name,
                Text = ExampleDisplayName.Format(sections[i].Name), Clicked = () => Select(index), Margin = (1, 0) };
            buttons.Add(button); stack.Add(button);
        }
        Add(menu = new ScrollView { Id = "DesktopSamples", Content = stack });
        Select(selected);
    }
    public void Select(int index)
    {
        if ((uint)index >= (uint)sections.Count || index == SelectedIndex) return;
        if (preview is not null) Remove(preview);
        if (!retained.TryGetValue(index, out preview)) retained.Add(index, preview = create(index));
        DesktopDemoShell.PrepareDesktop(preview);
        Add(preview);
        SelectedIndex = index;
        for (var i = 0; i < buttons.Count; i++) buttons[i].IsSelected = i == index;
        SelectionChanged?.Invoke();
        Invalidate();
    }
    protected override Size MeasureCore(Size available, IMeasureContext context)
    {
        menuWidth = available.Width >= 680 ? 190 : 150;
        menu.Measure((menuWidth, available.Height), context);
        preview?.Measure((NFloat.Max(1, available.Width - menuWidth - 32), NFloat.Max(1, available.Height - 32)), context);
        return available;
    }
    protected override void ArrangeCore(Rect rect, IMeasureContext context)
    {
        menu.Arrange((rect.X, rect.Y, menuWidth, rect.Height), context);
        preview?.Arrange((rect.X + menuWidth + 16, rect.Y + 16, NFloat.Max(1, rect.Width - menuWidth - 32), NFloat.Max(1, rect.Height - 32)), context);
    }
    protected override void RenderCore(IContext context)
    {
        context.SetFill(DesktopStyle.Canvas); context.FillRect(Frame);
        context.SetFill(Colors.White); context.FillRect((Frame.X, Frame.Y, menuWidth, Frame.Height));
        context.SetFill(DesktopStyle.Line); context.FillRect((Frame.X + menuWidth, Frame.Y, 1, Frame.Height));
        base.RenderCore(context);
    }
}
