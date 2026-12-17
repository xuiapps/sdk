using Android.App;
using Android.Content.PM;
using Android.Content;
using Android.OS;
using Xui.Runtime.Android.Actual;

namespace Xui.Apps.DemoApp;

[Activity(MainLauncher = true,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode |
        ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public sealed class MainActivity : XuiActivity
{
    protected override void OnCreate(Bundle? state)
    {
        base.OnCreate(state);
        Current = this;
        ReceiveRoute(Intent);
        DemoAppBootstrap.Run();
    }

    internal static MainActivity? Current { get; private set; }
    private const int SchedulingRequest = 5102;
    private TaskCompletionSource<bool>? pending;

    internal Task<bool> AskAsync(params string[] permissions)
    {
        string[] missing = permissions.Where(p => CheckSelfPermission(p) != Permission.Granted).ToArray();
        if (missing.Length == 0) return Task.FromResult(true);
        if (pending != null) throw new InvalidOperationException("Finish the current permission request first.");
        var request = new TaskCompletionSource<bool>();
        pending = request;
        RequestPermissions(missing, SchedulingRequest);
        return request.Task;
    }

    public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
        if (requestCode != SchedulingRequest) return;
        var request = pending;
        pending = null;
        request?.TrySetResult(grantResults.Length > 0 && grantResults.All(result => result == Permission.Granted));
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        ReceiveRoute(intent);
    }

    private static void ReceiveRoute(Intent? intent)
    {
        if (intent?.GetStringExtra("task-route") is not string route) return;
        intent.RemoveExtra("task-route");
        AndroidNotifications.Activations.Writer.TryWrite(route);
    }

    protected override void OnDestroy()
    {
        pending?.TrySetCanceled();
        if (ReferenceEquals(Current, this)) Current = null;
        base.OnDestroy();
    }
}
