using System.Xml.Linq;
using Microsoft.Extensions.DependencyInjection;
using Xui.Apps.DemoApp.Docs.Input;
using Xui.Apps.DemoApp.Docs.TextInput;
using Xui.Core.Abstract;
using Xui.Core.Abstract.Events;
using Xui.Core.Actual;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Core.UI.Input;
using Xui.Runtime.Software;
using Xui.Runtime.Test.Actual;
using Xunit;

namespace Xui.Tests.Docs.Examples;

public sealed class InputExamplesTest
{
    [Fact]
    public void DragCaptureIgnoresAnotherContactAndCancellationEndsTheSequence()
    {
        var drag = new DragPad();
        using var host = new ExampleHost(drag);
        Assert.Contains("50%", host.Text());
        var quarter = drag.LocalToGlobal(new(drag.Frame.X + 32 + (drag.Frame.Width - 64) / 4,
            drag.Frame.Y + drag.Frame.Height / 2));
        var threeQuarters = drag.LocalToGlobal(new(drag.Frame.X + 32 + (drag.Frame.Width - 64) * 3 / 4,
            drag.Frame.Y + drag.Frame.Height / 2));

        host.Touch(7, TouchPhase.Start, quarter);
        Assert.Same(drag, host.Window.RootView.EventRouter.GetCapturedView(7));
        Assert.IsAssignableFrom<IDrag>(host.Window.RootView.EventRouter.GetCapturedGesture(7));
        Assert.Contains("25%", host.Text());

        host.Touch(8, TouchPhase.Start, threeQuarters);
        host.Touch(8, TouchPhase.Move, threeQuarters);
        Assert.Contains("25%", host.Text());
        Assert.Null(host.Window.RootView.EventRouter.GetCapturedView(8));

        host.Touch(7, TouchPhase.Move, threeQuarters);
        Assert.Contains("75%", host.Text());
        host.Touch(7, TouchPhase.Cancel, threeQuarters);
        Assert.Null(host.Window.RootView.EventRouter.GetCapturedView(7));
        host.Touch(7, TouchPhase.Move, quarter);
        Assert.Contains("75%", host.Text());

        // A later contact can own a fresh sequence after cancellation.
        host.Touch(9, TouchPhase.Start, quarter);
        Assert.Same(drag, host.Window.RootView.EventRouter.GetCapturedView(9));
        Assert.Contains("25%", host.Text());
        host.Window.RootView.Content = null;
        Assert.Null(host.Window.RootView.EventRouter.GetCapturedView(9));
    }

    [Fact]
    public void KeyboardPadNeedsFocusAndReleasesItOnEscapeAndRemoval()
    {
        var pad = new KeyboardPad();
        using var host = new ExampleHost(pad);
        host.Render();
        Assert.False(host.Key(VirtualKey.Right));
        Assert.Contains("0", host.Text());

        var down = new MouseDownEventRef { Position = pad.LocalToGlobal(pad.Frame.Center), Button = MouseButton.Left };
        host.Window.OnMouseDown(ref down);
        Assert.Same(pad, host.Window.RootView.FocusedView);
        Assert.True(host.Key(VirtualKey.Right));
        Assert.Contains("1", host.Text());
        Assert.False(host.Key(VirtualKey.A));
        Assert.True(host.Key(VirtualKey.Escape));
        Assert.Null(host.Window.RootView.FocusedView);
        Assert.False(host.Key(VirtualKey.Right));
        Assert.Contains("1", host.Text());

        Assert.True(pad.Focus());
        host.Window.RootView.Content = null;
        Assert.Null(host.Window.RootView.FocusedView);
    }

    [Fact]
    public void NameFormObservesActiveEditsAndResynchronizesWhenReactivated()
    {
        var form = new NameForm();
        using var host = new ExampleHost(form);
        host.Render();
        var field = Assert.Single(Children(form).OfType<TextBox>());
        var greeting = Assert.Single(Children(form).OfType<Label>(), label => label.Text.StartsWith("Hello,"));
        Assert.Equal("Hello, Gigi!", greeting.Text);

        field.Editor.Text = "Ada";
        Assert.Equal("Hello, Ada!", greeting.Text);
        Assert.Contains("Hello, Ada!", host.Text());

        host.Window.RootView.Content = null;
        field.Editor.Text = "Grace";
        Assert.Equal("Hello, Ada!", greeting.Text);

        host.Window.RootView.Content = form;
        Assert.Equal("Hello, Grace!", greeting.Text);
        field.Editor.Text = "";
        Assert.Equal("A name makes this yours.", greeting.Text);
    }

    [Fact]
    public void EditingRecipesReplaceTheSelectedWordAndDeleteAWholeGrapheme()
    {
        Assert.Equal("Hello, Xui", EditingRecipe.ReplaceWord());
        Assert.Equal("Caf", EditingRecipe.DeleteOneGrapheme());
    }

    private static IEnumerable<View> Children(View view)
    {
        for (var index = 0; index < view.Count; index++) yield return view[index];
    }

    private sealed class ExampleHost : IDisposable
    {
        private readonly ServiceProvider services;
        public Window Window { get; }

        public ExampleHost(View content)
        {
            services = new ServiceCollection()
                .AddSingleton<IRuntime>(new TestPlatform())
                .AddSingleton<Xui.Core.Canvas.IFontSource>(Xui.Core.Fonts.Inter.Source)
                .BuildServiceProvider();
            Window = new Window(services)
            {
                DisplayArea = new(0, 0, 400, 600), SafeArea = new(0, 0, 400, 600), Content = content
            };
        }

        public string Render() => new SVGDocument
        {
            Content = Window.RootView, Size = (400, 600), FontUris = Xui.Core.Fonts.Inter.URIs
        }.RenderFigure(Window.RootView.Content?.GetType().Name ?? "input");

        public string[] Text() => XDocument.Parse(Render()).Descendants()
            .Where(element => element.Name.LocalName == "text").Select(element => element.Value).ToArray();

        public void Touch(int id, TouchPhase phase, Point position)
        {
            Span<Touch> touches = stackalloc Touch[1];
            touches[0] = new Touch { Index = id, Phase = phase, Position = position };
            var input = new TouchEventRef(touches);
            Window.OnTouch(ref input);
        }

        public bool Key(VirtualKey key)
        {
            var input = new KeyEventRef { Key = key };
            Window.OnKeyDown(ref input);
            return input.Handled;
        }

        public void Dispose()
        {
            Window.RootView.Content = null;
            Window.Dispose();
            services.Dispose();
        }
    }
}
