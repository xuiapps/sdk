using System.ComponentModel;
using Xui.Apps.DemoApp.Docs.State;
using Xui.Core.Abstract;
using Xui.Core.Actual;
using Xui.Core.UI;
using Xui.Runtime.Test.Actual;
using Xui.ToolKit.UI.Controllers;
using Xui.ToolKit.UI.Widgets;
using Xunit;

namespace Xui.ToolKit.UI.Tests;

public class ControllerTests
{
    private sealed class Services(IDispatcher? dispatcher = null) : IServiceProvider
    {
        private readonly TestPlatform runtime = new();
        public object? GetService(Type type) => type == typeof(IRuntime) ? runtime : type == typeof(IDispatcher) ? dispatcher : null;
    }

    [Fact]
    public void KeyedReorderPreservesFocusEditsAndActions()
    {
        using var window = new Window(new Services());
        var scope = new PartsExample();
        window.RootView.Content = scope;
        var panel = Assert.IsType<PartsList>(scope.Content);
        var rows = Assert.IsType<VerticalStack>(panel.Content);
        var first = rows[2];
        var editor = Assert.IsType<TextBox>(first[1]);
        editor.Text = "draft";
        Assert.True(editor.Focus());
        scope.Catalog.Insert();
        scope.Catalog.Items.Move(1, 2);
        window.RootView.Animate(default, default);
        Assert.Same(first, rows[4]);
        Assert.True(editor.IsFocused);
        Assert.Equal("draft", editor.Text);
        ((Button)first[0]).Clicked!();
        window.RootView.Animate(default, default);
        Assert.Contains("Left spindle", Assert.IsType<Button>(rows[5]).Text);
        var next = new PartsExample();
        window.RootView.Content = next;
        Assert.Null(panel.Catalog);
        next.Content = panel;
        Assert.Same(next.Catalog, panel.Catalog);
        Assert.Equal(5, panel.Content!.Count);
    }

    private sealed class QueueDispatcher : IDispatcher
    {
        public readonly System.Collections.Concurrent.ConcurrentQueue<Action> Work = new();
        public void Post(Action callback) => Work.Enqueue(callback);
    }

    [Fact]
    public void QueuedWorkerUpdateCannotFollowPanelToAnotherParent()
    {
        var dispatcher = new QueueDispatcher();
        using var window = new Window(new Services(dispatcher));
        var old = new ModelScope();
        window.RootView.Content = old;
        var panel = new ModelPanel();
        old.Content = panel;
        var worker = new Thread(() =>
        {
            old.Model.Child.Name = "first";
            old.Model.Child.Name = "second";
        });
        worker.Start();
        worker.Join();
        Assert.Single(dispatcher.Work);
        Assert.True(dispatcher.Work.TryDequeue(out var queued));
        old.Content = null;
        var next = new ModelScope();
        window.RootView.Content = next;
        next.Content = panel;
        var root = panel.Content;
        queued();
        window.RootView.Animate(default, default);
        Assert.Same(root, panel.Content);
        Assert.Same(next.Model, panel.Model);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NestedChangesTrackCurrentSourceAndCoalesce(bool manual)
    {
        using var window = new Window(new Services());
        var scope = new ModelScope();
        window.RootView.Content = scope;
        ModelPanel panel = manual ? new ManualPanel() : new ModelPanel();
        scope.Content = panel;
        var first = panel.Content;
        var a = scope.Model.Child;
        a.Name = "a";
        a.Name = "b";
        Assert.Equal("initial", ((Label)panel.Content!).Text);
        window.RootView.Animate(default, default);
        Assert.Equal("b", ((Label)panel.Content!).Text);
        Assert.Equal(manual, ReferenceEquals(first, panel.Content));
        scope.Model.Child = new();
        window.RootView.Animate(default, default);
        first = panel.Content;
        a.Name = "stale";
        window.RootView.Animate(default, default);
        Assert.Same(first, panel.Content);
        Assert.Equal("initial", ((Label)panel.Content!).Text);
        Assert.Same(panel.Model, scope.Model);
        Assert.NotSame(scope.Model, panel.GetService(typeof(TestModel)));
    }
}

internal sealed class TestModel : INotifyPropertyChanged
{
    private TestItem child = new();
    public TestItem Child { get => child; set { child = value; PropertyChanged?.Invoke(this, new(nameof(Child))); } }
    public event PropertyChangedEventHandler? PropertyChanged;
}

internal sealed class TestItem : INotifyPropertyChanged
{
    private string name = "initial";
    public string Name { get => name; set { name = value; PropertyChanged?.Invoke(this, new(nameof(Name))); } }
    public event PropertyChangedEventHandler? PropertyChanged;
}

internal sealed partial class ModelScope : ViewController
{
    [Export] public TestModel Model { get; } = new();
    protected override View Template() => new Label();
}

internal partial class ModelPanel : ViewController
{
    [Import] public TestModel Model { get; private set; } = null!;
    [Export] private TestModel Local { get; } = new();
    protected override View Template() => new Label { Text = Model.Child.Name };
}

internal sealed class ManualPanel : ModelPanel, IControllerViewUpdate
{
    public View Rebind(View? root)
    {
        var label = (Label?)root ?? new Label();
        label.Text = Observe(Observe(Model, nameof(Model.Child)).Child, nameof(TestItem.Name)).Name;
        return label;
    }
}
