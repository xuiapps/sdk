using System.Collections.Specialized;
using System.ComponentModel;
using Xui.Core.Actual;
using Xui.Core.UI;

namespace Xui.ToolKit.UI.Controllers;

/// <summary>Resolves a property from the parent service hierarchy on attachment.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class ImportAttribute : Attribute;

/// <summary>Publishes an application-owned member by its declared type.</summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
public sealed class ExportAttribute : Attribute;

/// <summary>Generates an identity-preserving update from a C# view template.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class AutoRebindAttribute : Attribute;

/// <summary>Updates the live tree. Return the root that should be displayed after this pass.</summary>
public interface IControllerViewUpdate
{
    /// <summary>Builds or updates the controller's root.</summary>
    View Rebind(View? root);
}

/// <summary>A service scope and single-child host for an application component.</summary>
public abstract partial class ViewController : Border
{
    private volatile Dictionary<object, HashSet<string>> dependencies = new(ReferenceEqualityComparer.Instance);
    private volatile Dictionary<object, HashSet<string>>? collecting;
    private volatile Attachment? attachment;
    private bool dirty;

    private sealed class Attachment(ViewController owner, IDispatcher? dispatcher)
    {
        private readonly int uiThread = Environment.CurrentManagedThreadId;
        private int pending;
        public void Notify()
        {
            if (Environment.CurrentManagedThreadId == uiThread) Mark();
            else if (dispatcher is null) throw new InvalidOperationException("Background notifications require a UI dispatcher.");
            else if (Interlocked.Exchange(ref pending, 1) == 0) dispatcher.Post(Mark);
        }

        private void Mark()
        {
            Interlocked.Exchange(ref pending, 0);
            if (owner.attachment != this || owner.dirty) return;
            owner.dirty = true;
            owner.RequestAnimationFrame();
        }
    }

    /// <summary>Marker for an explicit item identity in a template initializer.</summary>
    protected static TemplateKey Key => default;
    /// <summary>Constructs the component tree.</summary>
    protected abstract View Template();
    /// <summary>Evaluates the template with generated dependency tracking.</summary>
    protected virtual View BuildTemplate() => Template();
    /// <summary>Resolves services upstream, including when a local export shadows the import.</summary>
    protected object? GetImportedService(Type type) => base.GetService(type);
    /// <summary>Returns a locally published service.</summary>
    protected virtual object? GetExportedService(Type type) => null;
    /// <inheritdoc/>
    public override object? GetService(Type serviceType) => GetExportedService(serviceType) ?? base.GetService(serviceType);
    /// <summary>Assigns or clears generated import properties.</summary>
    protected virtual void BindImports(bool attached) { }
    /// <summary>Called after imports are available and before any child attaches.</summary>
    protected virtual void OnImportsReady() { }

    /// <inheritdoc/>
    protected override void OnAttach(ref AttachEventRef e)
    {
        base.OnAttach(ref e);
        BindImports(true);
        OnImportsReady();
        var dispatcher = GetImportedService(typeof(IDispatcher)) as IDispatcher
            ?? (GetImportedService(typeof(IRuntime)) as IRuntime)?.MainDispatcher;
        attachment = new(this, dispatcher);
        UpdateContent();
    }

    /// <inheritdoc/>
    protected override void OnDetach(ref DetachEventRef e)
    {
        attachment = null;
        dirty = false;
        foreach (var source in dependencies.Keys) Unsubscribe(source);
        dependencies = new(ReferenceEqualityComparer.Instance);
        Content = null;
        ResetNodes();
        BindImports(false);
        base.OnDetach(ref e);
    }

    /// <summary>Queues a rebind before layout on the next animation frame.</summary>
    public void RequestRebind() => attachment?.Notify();

    /// <inheritdoc/>
    protected override void AnimateCore(TimeSpan previousTime, TimeSpan currentTime)
    {
        if (dirty) UpdateContent();
        base.AnimateCore(previousTime, currentTime);
    }

    private void UpdateContent()
    {
        dirty = false;
        collecting = new(ReferenceEqualityComparer.Instance);
        try
        {
            Content = this is IControllerViewUpdate updater ? updater.Rebind(Content) : BuildTemplate();
            foreach (var source in dependencies.Keys)
                if (!collecting.ContainsKey(source)) Unsubscribe(source);
            dependencies = collecting;
        }
        catch
        {
            foreach (var source in collecting.Keys)
                if (!dependencies.ContainsKey(source)) Unsubscribe(source);
            throw;
        }
        finally { collecting = null; }
    }

    /// <summary>Records a property or collection dependency during the current update.</summary>
    protected T Observe<T>(T source, string property = "")
    {
        if (collecting != null && source is INotifyPropertyChanged or INotifyCollectionChanged)
        {
            if (!collecting.TryGetValue(source, out var names))
            {
                collecting.Add(source, names = new());
                if (!dependencies.ContainsKey(source)) Subscribe(source);
            }
            names.Add(property);
        }
        return source;
    }

    /// <summary>Tracks a collection returned by a template expression.</summary>
    protected T ObserveCollection<T>(T value) => value is INotifyCollectionChanged ? Observe(value, "[]") : value;

    private void Subscribe(object source)
    {
        if (source is INotifyPropertyChanged p) p.PropertyChanged += PropertyChanged;
        if (source is INotifyCollectionChanged c) c.CollectionChanged += CollectionChanged;
    }

    private void Unsubscribe(object source)
    {
        if (source is INotifyPropertyChanged p) p.PropertyChanged -= PropertyChanged;
        if (source is INotifyCollectionChanged c) c.CollectionChanged -= CollectionChanged;
    }

    private void PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        var target = attachment;
        if (collecting != null || sender != null && dependencies.TryGetValue(sender, out var names) &&
            (string.IsNullOrEmpty(e.PropertyName) || names.Contains("") || names.Contains(e.PropertyName)))
            target?.Notify();
    }
    private void CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => RequestRebind();
}
