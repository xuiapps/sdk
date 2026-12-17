namespace Xui.ToolKit.UI.Services;

/// <summary>Result of requesting a scheduling capability in response to a user action.</summary>
public enum SchedulingAccess
{
    /// <summary>The app may use the capability.</summary>
    Granted,
    /// <summary>Permission was declined or restricted.</summary>
    Denied,
    /// <summary>The host does not provide the capability.</summary>
    Unavailable
}

/// <summary>A local notification with a stable replacement key and app-defined activation route.</summary>
public sealed record LocalReminder(string Id, DateTimeOffset FireAt, string Title, string Body, string Route);

/// <summary>Host-provided scheduling and activation of device-local reminders.</summary>
public interface ILocalNotifications
{
    /// <summary>Request permission interactively.</summary>
    Task<SchedulingAccess> RequestAccessAsync();
    /// <summary>Schedule a future reminder, replacing any request with the same ID.</summary>
    Task ScheduleAsync(LocalReminder reminder);
    /// <summary>Remove any pending reminder with this ID.</summary>
    Task CancelAsync(string id);
    /// <summary>Read activation routes including taps received before the app was ready.</summary>
    IAsyncEnumerable<string> ReadActivationsAsync(CancellationToken cancellationToken);
}

/// <summary>A calendar that can receive events, identified independently of its display name.</summary>
public sealed record WritableCalendar(string Id, string Name);

/// <summary>A timed event requested by the app.</summary>
public sealed record CalendarAppointment(string CalendarId, string Title, DateTimeOffset Start, DateTimeOffset End);

/// <summary>Host-provided access to the user's writable calendars.</summary>
public interface ICalendarEvents
{
    /// <summary>Request permission to create and maintain linked events.</summary>
    Task<SchedulingAccess> RequestAccessAsync();
    /// <summary>List destinations the user can choose.</summary>
    Task<IReadOnlyList<WritableCalendar>> GetWritableCalendarsAsync();
    /// <summary>Create or edit an event and return its current opaque identifier.</summary>
    Task<string> SaveAsync(CalendarAppointment appointment, string? eventId);
    /// <summary>Remove the linked event if it still exists.</summary>
    Task RemoveAsync(string eventId);
}
