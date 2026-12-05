namespace Xui.Apps.DemoApp.Docs.State;

#region AsyncStatus
using System;
using System.Threading;
using System.Threading.Tasks;
using Xui.Core.Actual;
using Xui.Core.UI;

public sealed class AsyncStatus : Label
{
    private readonly IDispatcher dispatcher;
    private readonly Func<CancellationToken, Task<string>> load;
    private CancellationTokenSource? request;

    public AsyncStatus(IDispatcher dispatcher, Func<CancellationToken, Task<string>> load)
    {
        this.dispatcher = dispatcher;
        this.load = load;
        Text = "Waiting to open";
    }

    protected override void OnActivate()
    {
        base.OnActivate();
        Text = "Loading...";
        var current = new CancellationTokenSource();
        request = current;
        _ = LoadAsync(current);
    }

    private async Task LoadAsync(CancellationTokenSource current)
    {
        var token = current.Token;
        try
        {
            var result = await load(token).ConfigureAwait(false);
            dispatcher.Post(() => { if (ReferenceEquals(request, current)) Text = result; });
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception)
        {
            dispatcher.Post(() => { if (ReferenceEquals(request, current)) Text = "Could not load. Reopen to retry."; });
        }
    }

    protected override void OnDeactivate()
    {
        var old = request;
        request = null; // Reject a completion already queued on the UI thread.
        old?.Cancel();
        old?.Dispose();
        base.OnDeactivate();
    }
}
#endregion
