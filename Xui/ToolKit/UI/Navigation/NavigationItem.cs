using Xui.Core.UI;

namespace Xui.ToolKit.UI.Navigation;

/// <summary>A named destination whose content is created when first opened.</summary>
/// <param name="Id">Stable application-defined destination identifier.</param>
/// <param name="Title">Label shown in navigation and the page header.</param>
/// <param name="Create">Creates a fresh, unattached view for this destination.</param>
public sealed record NavigationItem(string Id, string Title, Func<View> Create);
