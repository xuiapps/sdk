using Xui.Apps.DemoApp;
using Xui.Apps.DemoApp.Docs.State.Gifts;
using Microsoft.Extensions.DependencyInjection;
using Xui.Core.Fonts;
using Xui.Core.UI;
using Xui.Runtime.Test;

namespace Xui.Tests.Integration.DemoApp;

public class GiftBoxTest
{
    [Fact]
    public void PackAndResolve()
    {
        using var app = new TestSinglePageApp<Application, MainWindow>((900, 760), configure: services => services.AddSingleton(
            DocumentationDemoLaunch.Parse(["--demo", "state/gift-box"])), fontSource: Inter.Source);
        app.Run(() =>
        {
            app.Render();
            void Tap(string id)
            {
                app.Tap("Gift." + id);
                app.Advance(TimeSpan.FromMilliseconds(20));
            }
            var note = Assert.IsAssignableFrom<TextBox>(app.RequireView("Gift.Note", "editing the gift note"));
            note.Text = "Open on a rainy Sunday";
            Tap("Letterbox");
            Assert.Contains("Too tall for Letterbox", app.Snapshot("ShallowBox"));
            Tap("Slim");
            Tap("Shelf.Prompts");
            Assert.Same(note, app.RequireView("Gift.Note", "preserving the note editor"));
            Assert.Contains("Writing prompt deck", app.Snapshot("Packed"));
            Tap("Preview");
            Tap("Open");
            Assert.Contains("Open on a rainy Sunday", app.Snapshot("Recipient"));
            Tap("Resume");
            Assert.Equal(note.Text, Assert.IsAssignableFrom<TextBox>(app.RequireView("Gift.Note", "restoring the draft")).Text);
        });
    }

    [Fact]
    public void PhoneShelvesFollowTheTray()
    {
        using var app = new TestSinglePageApp<Application, MainWindow>((375, 700), configure: services => services.AddSingleton(
            DocumentationDemoLaunch.Parse(["--demo", "state/gift-box"])), fontSource: Inter.Source);
        app.Run(() =>
        {
            app.Render();
            app.Tap("Gift.Letterbox");
            var shelf = app.RequireView("Gift.Shelf.Prompts", "checking phone layout");
            var note = app.RequireView("Gift.Note", "checking phone layout");
            Assert.True(shelf.Frame.Top > note.Frame.Bottom);
            Assert.Contains("Gift shelves", app.Snapshot("Phone"));
            app.Tap("Gift.Theme.TeaBreak");
            app.Tap("Gift.Replace.PaperTrail");
            Assert.NotNull(app.Window.RootView.FindViewById("Gift.Shelf.Tea"));
            Assert.Null(app.Window.RootView.FindViewById("Gift.Shelf.Prompts"));
        });
    }

    [Fact]
    public void DiscoveriesAndConflictsFollowTheDraft()
    {
        var box = new GiftBox();
        box.SetBox(true);
        Assert.Contains(Gift.Jar, box.Conflicts);
        box.Swap(Gift.Jar, Gift.Matches);
        box.Offer(Gift.Postcards);
        Assert.True(box.Known(Gift.Stamps));
        box.Offer(Gift.Stamps);
        Assert.Equal(Gift.Stamps, box.SwapIn);
        Assert.False(box.CanSwap(Gift.Postcards, Gift.Stamps));
        box.Swap(Gift.Matches, Gift.Stamps);
        box.Remove(Gift.Postcards);
        Assert.True(box.Known(Gift.Stamps));
        Assert.Contains(Gift.Stamps, box.Conflicts);
        box.ChooseTheme(GiftTheme.TeaBreak);
        box.ReplaceTheme(GiftTheme.PaperTrail);
        Assert.Contains(Gift.Notebook, box.Packed);
        Assert.Contains(Gift.Notebook, box.Conflicts);
        Assert.DoesNotContain(Gift.Prompts, box.Shelf);
    }
}
