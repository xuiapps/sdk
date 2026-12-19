using Xui.Core.UI;

namespace Xui.ToolKit.UI.Mobile.Navigation;

/// <summary>Local navigation stack for pages built from application state.</summary>
public class PageHost : ViewCollection
{
    private readonly Stack<Action> pages = new();

    /// <summary>Replace the local navigation history with one page.</summary>
    protected void ShowRoot(Action build)
    {
        pages.Clear();
        PushPage(build);
    }

    /// <summary>Build a detail page, retaining the previous builder for Back.</summary>
    protected void PushPage(Action build)
    {
        pages.Push(build);
        build();
    }

    /// <summary>Rebuild the previous page from current application state.</summary>
    protected void PopPage() => TryPopPage();

    /// <summary>Return false at the root so the enclosing navigator can handle Back.</summary>
    public bool TryPopPage()
    {
        if (pages.Count <= 1) return false;
        pages.Pop();
        pages.Peek()();
        return true;
    }
}
