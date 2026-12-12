using Xui.Core.UI;

namespace Xui.ToolKit.UI.Controllers;

public abstract partial class ViewController
{
    private sealed class Node(View? view)
    {
        public View? View { get; } = view;
        public Dictionary<(int Site, object? Key), Node> Children { get; set; } = new();
        public Dictionary<int, object?> Values { get; } = new();
    }

    private Node root = new(null);
    private Node? current;
    private Dictionary<(int Site, object? Key), Node>? next;

    private void ResetNodes() => root = new(null);

    /// <summary>Starts a keyed update at the root of the template.</summary>
    protected View ReconcileTemplate(Func<View> template)
    {
        View result = null!;
        InScope(root, () => result = template());
        return result;
    }

    private void InScope(Node node, Action configure)
    {
        var parent = current;
        var siblings = next;
        current = node;
        next = new();
        try
        {
            configure();
            node.Children = next;
        }
        finally
        {
            current = parent;
            next = siblings;
        }
    }

    /// <summary>Reuses a view at this construction site within the current parent.</summary>
    protected T BindNode<T>(int site, object? key, Func<T> create, Action<T> configure) where T : View
    {
        var identity = (site, key);
        if (next!.ContainsKey(identity))
            throw new InvalidOperationException($"Duplicate template identity at site {site} (key '{key}').");
        if (!current!.Children.TryGetValue(identity, out var node)) node = new(create());
        next.Add(identity, node);
        var view = (T)node.View!;
        InScope(node, () => configure(view));
        return view;
    }

    /// <summary>Assigns a template input only when its bound value changes.</summary>
    protected void BindValue<T>(int slot, T value, Action<T> assign)
    {
        if (current!.Values.TryGetValue(slot, out var old) && Equals(old, value)) return;
        assign(value);
        current.Values[slot] = value;
    }

    /// <summary>Applies the ordered children while preserving retained child instances.</summary>
    protected static void BindChildren(ViewCollection parent, ReadOnlySpan<View> children)
    {
        var desired = new HashSet<View>(ReferenceEqualityComparer.Instance);
        foreach (var child in children)
            if (!desired.Add(child)) throw new InvalidOperationException("Duplicate child in template.");
        for (int i = parent.Count - 1; i >= 0; i--)
            if (!desired.Contains(parent[i])) parent.Remove(parent[i]);
        for (int i = 0; i < children.Length; i++)
        {
            var child = children[i];
            if (i < parent.Count && ReferenceEquals(parent[i], child)) continue;
            if (child.Parent != parent) parent.Add(child);
            int index = i;
            while (!ReferenceEquals(parent[index], child)) index++;
            parent.Move(index, i);
        }
    }
}
