#if IOS
using System.Threading.Channels;
using EventKit;
using Foundation;
using UserNotifications;
using Xui.ToolKit.UI.Services;

namespace Xui.Apps.DemoApp;

internal sealed class AppleNotifications : UNUserNotificationCenterDelegate, ILocalNotifications
{
    private readonly Channel<string> activations = Channel.CreateUnbounded<string>();
    private readonly UNUserNotificationCenter center = UNUserNotificationCenter.Current;

    public AppleNotifications() => center.Delegate = this;

    public async Task<SchedulingAccess> RequestAccessAsync()
    {
        var (granted, error) = await center.RequestAuthorizationAsync(
            UNAuthorizationOptions.Alert | UNAuthorizationOptions.Sound);
        if (error != null) throw new NSErrorException(error);
        return granted ? SchedulingAccess.Granted : SchedulingAccess.Denied;
    }

    public async Task ScheduleAsync(LocalReminder reminder)
    {
        double seconds = (reminder.FireAt - DateTimeOffset.UtcNow).TotalSeconds;
        if (seconds <= 0) throw new ArgumentOutOfRangeException(nameof(reminder));
        using var content = new UNMutableNotificationContent
        {
            Title = reminder.Title, Body = reminder.Body, Sound = UNNotificationSound.Default,
            UserInfo = NSDictionary.FromObjectAndKey(new NSString(reminder.Route), new NSString("route"))
        };
        using var trigger = UNTimeIntervalNotificationTrigger.CreateTrigger(Math.Max(1, seconds), false);
        using var request = UNNotificationRequest.FromIdentifier(reminder.Id, content, trigger);
        await center.AddNotificationRequestAsync(request);
    }

    public Task CancelAsync(string id)
    {
        center.RemovePendingNotificationRequests([id]);
        center.RemoveDeliveredNotifications([id]);
        return Task.CompletedTask;
    }

    public override void WillPresentNotification(UNUserNotificationCenter center, UNNotification notification,
        Action<UNNotificationPresentationOptions> completionHandler) =>
        completionHandler(UNNotificationPresentationOptions.Banner | UNNotificationPresentationOptions.Sound);

    public override void DidReceiveNotificationResponse(UNUserNotificationCenter center,
        UNNotificationResponse response, Action completionHandler)
    {
        try
        {
            if (response.Notification.Request.Content.UserInfo["route"] is NSString route)
                activations.Writer.TryWrite(route.ToString());
        }
        finally { completionHandler(); }
    }

    public IAsyncEnumerable<string> ReadActivationsAsync(CancellationToken cancellationToken) =>
        activations.Reader.ReadAllAsync(cancellationToken);
}

internal sealed class AppleCalendars : ICalendarEvents, IDisposable
{
    private readonly EKEventStore store = new();

    public async Task<SchedulingAccess> RequestAccessAsync()
    {
        bool granted;
        NSError? error;
        if (OperatingSystem.IsIOSVersionAtLeast(17)) (granted, error) = await store.RequestFullAccessToEventsAsync();
        else (granted, error) = await store.RequestAccessAsync(EKEntityType.Event);
        if (error != null) throw new NSErrorException(error);
        return granted ? SchedulingAccess.Granted : SchedulingAccess.Denied;
    }

    public Task<IReadOnlyList<WritableCalendar>> GetWritableCalendarsAsync() =>
        Task.FromResult<IReadOnlyList<WritableCalendar>>(store.GetCalendars(EKEntityType.Event)
            .Where(c => c.AllowsContentModifications)
            .Select(c => new WritableCalendar(c.CalendarIdentifier, c.Title)).ToArray());

    public Task<string> SaveAsync(CalendarAppointment appointment, string? eventId)
    {
        if (appointment.End <= appointment.Start) throw new ArgumentOutOfRangeException(nameof(appointment));
        using var item = eventId == null ? EKEvent.FromStore(store)
            : store.EventFromIdentifier(eventId) ?? throw new InvalidOperationException("The linked event was removed.");
        item.Calendar = store.GetCalendar(appointment.CalendarId) ?? throw new InvalidOperationException("Calendar unavailable.");
        item.Title = appointment.Title;
        item.StartDate = NSDate.FromTimeIntervalSince1970(appointment.Start.ToUnixTimeSeconds());
        item.EndDate = NSDate.FromTimeIntervalSince1970(appointment.End.ToUnixTimeSeconds());
        if (!store.SaveEvent(item, EKSpan.ThisEvent, out var error)) throw new NSErrorException(error!);
        return Task.FromResult(item.EventIdentifier!);
    }

    public Task RemoveAsync(string eventId)
    {
        using var item = store.EventFromIdentifier(eventId);
        if (item != null && !store.RemoveEvent(item, EKSpan.ThisEvent, true, out var error)) throw new NSErrorException(error!);
        return Task.CompletedTask;
    }

    public void Dispose() => store.Dispose();
}
#endif
