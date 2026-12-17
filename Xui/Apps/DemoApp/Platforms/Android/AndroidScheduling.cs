#if ANDROID
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Provider;
using System.Threading.Channels;
using Xui.ToolKit.UI.Services;
using Uri = Android.Net.Uri;

namespace Xui.Apps.DemoApp;

internal sealed class AndroidNotifications(MainActivity activity) : ILocalNotifications
{
    internal const string ChannelId = "task-reminders";
    internal static readonly Channel<string> Activations = Channel.CreateUnbounded<string>();
    private NotificationManager Manager => (NotificationManager)activity.GetSystemService(Context.NotificationService)!;
    private static AlarmManager Alarms(Context host) => (AlarmManager)host.GetSystemService(Context.AlarmService)!;

    public async Task<SchedulingAccess> RequestAccessAsync()
    {
        Manager.CreateNotificationChannel(new NotificationChannel(ChannelId, "Task reminders", NotificationImportance.Default));
        if (OperatingSystem.IsAndroidVersionAtLeast(33) &&
            !await activity.AskAsync("android.permission.POST_NOTIFICATIONS")) return SchedulingAccess.Denied;
        return Manager.AreNotificationsEnabled() && Manager.GetNotificationChannel(ChannelId)?.Importance != NotificationImportance.None
            ? SchedulingAccess.Granted : SchedulingAccess.Denied;
    }

    private static Intent Alarm(Context host, string id) => new Intent(host, typeof(TaskReminderReceiver))
        .SetData(Uri.Parse("xui-reminder://alarm/" + System.Uri.EscapeDataString(id)))!;

    public Task ScheduleAsync(LocalReminder reminder)
    {
        Schedule(activity, reminder);
        return Task.CompletedTask;
    }

    internal static void Schedule(Context host, LocalReminder reminder)
    {
        if (reminder.FireAt <= DateTimeOffset.UtcNow) throw new ArgumentOutOfRangeException(nameof(reminder));
        using var intent = Alarm(host, reminder.Id);
        intent.PutExtra("route", reminder.Route).PutExtra("title", reminder.Title).PutExtra("body", reminder.Body);
        using var pending = PendingIntent.GetBroadcast(host, 0, intent, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent)!;
        Alarms(host).SetAndAllowWhileIdle(AlarmType.RtcWakeup, reminder.FireAt.ToUnixTimeMilliseconds(), pending);
    }

    public Task CancelAsync(string id)
    {
        using var intent = Alarm(activity, id);
        using var pending = PendingIntent.GetBroadcast(activity, 0, intent, PendingIntentFlags.Immutable | PendingIntentFlags.NoCreate);
        if (pending != null) { Alarms(activity).Cancel(pending); pending.Cancel(); }
        Manager.Cancel(intent.DataString, 0);
        return Task.CompletedTask;
    }

    public IAsyncEnumerable<string> ReadActivationsAsync(CancellationToken cancellationToken) =>
        Activations.Reader.ReadAllAsync(cancellationToken);
}

[BroadcastReceiver(Exported = false)]
[IntentFilter([Intent.ActionBootCompleted, Intent.ActionMyPackageReplaced])]
public sealed class RestoreTaskReminders : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context == null || intent?.Action is not (Intent.ActionBootCompleted or Intent.ActionMyPackageReplaced)) return;
        var book = new Pages.Tasks.TaskBook(Pages.Tasks.TaskBook.DefaultPath);
        foreach (var task in book.Entries)
        {
            if (task.Done || task.Schedule is not { } schedule || task.ScheduledOffsets.IsDefaultOrEmpty) continue;
            foreach (int offset in task.ScheduledOffsets.Intersect(schedule.MinutesBefore))
            {
                var fireAt = schedule.Due.AddMinutes(-offset);
                if (fireAt <= DateTimeOffset.UtcNow) continue;
                AndroidNotifications.Schedule(context, new LocalReminder($"{task.Id:N}-{offset}", fireAt,
                    task.Title, "Task due " + schedule.Due.ToLocalTime().ToString("g"), task.Id.ToString()));
            }
        }
    }
}

[BroadcastReceiver(Exported = false)]
public sealed class TaskReminderReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context == null || intent?.GetStringExtra("route") is not string route) return;
        var manager = (NotificationManager)context.GetSystemService(Context.NotificationService)!;
        if (!manager.AreNotificationsEnabled()) return;
        using var open = new Intent(context, typeof(MainActivity));
        open.SetData(intent.Data).PutExtra("task-route", route).SetFlags(ActivityFlags.SingleTop | ActivityFlags.ClearTop);
        using var tap = PendingIntent.GetActivity(context, 0, open, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
        using var builder = new Notification.Builder(context, AndroidNotifications.ChannelId);
        using var notification = builder.SetContentTitle(intent.GetStringExtra("title"))
            .SetContentText(intent.GetStringExtra("body")).SetSmallIcon(context.ApplicationInfo!.Icon)
            .SetAutoCancel(true).SetContentIntent(tap).Build();
        manager.Notify(intent.DataString, 0, notification);
    }
}

internal sealed class AndroidCalendars(MainActivity activity) : ICalendarEvents
{
    private ContentResolver Resolver => activity.ContentResolver!;
    public async Task<SchedulingAccess> RequestAccessAsync() =>
        await activity.AskAsync("android.permission.READ_CALENDAR", "android.permission.WRITE_CALENDAR")
            ? SchedulingAccess.Granted : SchedulingAccess.Denied;

    public Task<IReadOnlyList<WritableCalendar>> GetWritableCalendarsAsync()
    {
        var result = new List<WritableCalendar>();
        using var cursor = Resolver.Query(CalendarContract.Calendars.ContentUri!,
            ["_id", "calendar_displayName"], "calendar_access_level >= 500", null, "calendar_displayName");
        while (cursor?.MoveToNext() == true)
            result.Add(new WritableCalendar(cursor.GetLong(0).ToString(System.Globalization.CultureInfo.InvariantCulture), cursor.GetString(1)!));
        return Task.FromResult<IReadOnlyList<WritableCalendar>>(result);
    }

    private static Uri EventUri(string id) => ContentUris.WithAppendedId(CalendarContract.Events.ContentUri!,
        long.Parse(id, System.Globalization.CultureInfo.InvariantCulture))!;

    public Task<string> SaveAsync(CalendarAppointment appointment, string? eventId)
    {
        if (appointment.End <= appointment.Start) throw new ArgumentOutOfRangeException(nameof(appointment));
        using var values = new ContentValues();
        values.Put("calendar_id", long.Parse(appointment.CalendarId, System.Globalization.CultureInfo.InvariantCulture));
        values.Put("title", appointment.Title);
        values.Put("dtstart", appointment.Start.ToUnixTimeMilliseconds());
        values.Put("dtend", appointment.End.ToUnixTimeMilliseconds());
        values.Put("eventTimezone", TimeZoneInfo.Local.Id);
        if (eventId != null)
        {
            if (Resolver.Update(EventUri(eventId), values, null, null) == 0) throw new InvalidOperationException("The linked event was removed.");
            return Task.FromResult(eventId);
        }
        var uri = Resolver.Insert(CalendarContract.Events.ContentUri!, values);
        return Task.FromResult(uri?.LastPathSegment ?? throw new InvalidOperationException("Calendar could not save the event."));
    }

    public Task RemoveAsync(string eventId)
    {
        Resolver.Delete(EventUri(eventId), null, null);
        return Task.CompletedTask;
    }
}
#endif
