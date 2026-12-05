using Xui.Core.UI;
using Xui.ToolKit.UI.Widgets;

namespace Xui.Apps.DemoApp.Pages.Testing;

/// <summary>Owns the secondary window for exactly as long as this page is active.</summary>
public sealed class ClockExample : Example, IDisposable
{
    private readonly Button toggle;
    private ClockWindow? clock;
    private bool registered;

    public ClockExample()
    {
        Title = "Clock";
        toggle = new Button { Id = "Clock.Toggle", Text = "Open Clock", Clicked = Toggle };
        Content = new VerticalStack { Margin = 24, Content = [toggle] };
    }

    private void Toggle()
    {
        if (clock is not null) { Dispose(); return; }
        if (GetService(typeof(Func<ClockWindow>)) is not Func<ClockWindow> create) return;
        var window = create();
        clock = window;
        window.Released += OnReleased;
        toggle.Text = "Close Clock";
        try { window.Show(); }
        catch { Dispose(); throw; }
    }

    private void OnReleased()
    {
        clock = null;
        toggle.Text = "Open Clock";
    }

    protected override void OnActivate()
    {
        base.OnActivate();
        if (!registered && this.TryFindParent<RootView>(out var root))
        {
            root.Window.DisposeQueue.Add(this);
            registered = true;
        }
    }

    protected override void OnDeactivate()
    {
        Dispose();
        base.OnDeactivate();
    }

    public void Dispose() => clock?.Dispose();
}
