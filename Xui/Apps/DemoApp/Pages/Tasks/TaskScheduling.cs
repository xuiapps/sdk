using Xui.ToolKit.UI.Services;

namespace Xui.Apps.DemoApp.Pages.Tasks;

public sealed class TaskScheduling(TaskBook book, ILocalNotifications? notifications, ICalendarEvents? calendars)
{
    public async Task ApplyAsync(Guid id)
    {
        Exception? reminderError = null;
        try { await ApplyRemindersAsync(book.Find(id)); }
        catch (Exception ex) { reminderError = ex; }
        try { await ApplyCalendarAsync(book.Find(id)); }
        catch (Exception ex) when (reminderError != null)
        {
            throw new InvalidOperationException($"{reminderError.Message} {ex.Message}", new AggregateException(reminderError, ex));
        }
        if (reminderError != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(reminderError);
    }

    private async Task ApplyRemindersAsync(TaskEntry entry)
    {
        Guid id = entry.Id;
        var schedule = entry.Schedule;
        var desired = schedule == null || entry.Done ? [] : schedule.MinutesBefore
            .Where(m => schedule.Due.AddMinutes(-m) > DateTimeOffset.UtcNow).Distinct().ToArray();
        var previous = entry.ScheduledOffsets.IsDefault ? [] : entry.ScheduledOffsets;
        if (previous.Length > 0 || desired.Length > 0)
        {
            if (notifications == null || (desired.Length > 0 && await notifications.RequestAccessAsync() != SchedulingAccess.Granted))
                throw new InvalidOperationException("Allow notifications to update this task’s reminders.");
            foreach (var m in previous.Except(desired))
            {
                await notifications.CancelAsync($"{id:N}-{m}");
                previous = previous.Remove(m);
                book.RememberOffsets(id, previous);
            }
            foreach (var m in desired)
            {
                await notifications.ScheduleAsync(new LocalReminder($"{id:N}-{m}", schedule!.Due.AddMinutes(-m),
                    entry.Title, "Task due " + schedule.Due.ToLocalTime().ToString("g"), id.ToString()));
                if (!previous.Contains(m))
                {
                    previous = previous.Add(m);
                    book.RememberOffsets(id, previous);
                }
            }
        }

    }

    private async Task ApplyCalendarAsync(TaskEntry entry)
    {
        Guid id = entry.Id;
        var schedule = entry.Schedule;
        if (schedule?.CalendarId == null && entry.EventId == null) return;
        if (calendars == null || await calendars.RequestAccessAsync() != SchedulingAccess.Granted)
            throw new InvalidOperationException("Allow calendar access to update the linked event.");
        if (schedule?.CalendarId is string calendar)
        {
            var eventId = await calendars.SaveAsync(new CalendarAppointment(calendar, entry.Title,
                schedule.Due, schedule.Due.AddMinutes(30)), entry.EventId);
            if (entry.EventId != eventId) book.RememberEvent(id, eventId);
        }
        else
        {
            await calendars.RemoveAsync(entry.EventId!);
            book.RememberEvent(id, null);
        }
    }
}
