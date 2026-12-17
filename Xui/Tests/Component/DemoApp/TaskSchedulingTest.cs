using Xui.Apps.DemoApp.Pages.Tasks;
using Xui.ToolKit.UI.Services;

namespace Xui.Tests.DemoApp;

public class TaskSchedulingTest
{
    [Fact]
    public async Task RescheduleAfterRestartThenCompleteAndUnlink()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            string path = Path.Combine(dir.FullName, "tasks.json");
            var book = new TaskBook(path);
            var entry = book.Add("Market", TaskProfile.Shopping);
            var start = DateTimeOffset.UtcNow.AddDays(1);
            book.SetSchedule(entry.Id, new(start, [30, 60], "personal"));
            var device = new Device();
            await new TaskScheduling(book, device, device).ApplyAsync(entry.Id);
            Assert.Equal(2, device.Pending.Count);
            Assert.All(device.Pending.Values, r => Assert.Equal(entry.Id.ToString(), r.Route));
            book = new TaskBook(path);
            var sync = new TaskScheduling(book, device, device);
            book.SetSchedule(entry.Id, new(start.AddHours(1), [30], "personal"));
            await sync.ApplyAsync(entry.Id);
            Assert.Equal(start.AddMinutes(30), Assert.Single(device.Pending).Value.FireAt);
            Assert.Equal("event-1", device.LastUpdated);
            book.Toggle(entry.Id);
            await sync.ApplyAsync(entry.Id);
            Assert.Empty(device.Pending);
            book.SetSchedule(entry.Id, null);
            await sync.ApplyAsync(entry.Id);
            Assert.Equal("event-1", device.Removed);
            Assert.Null(new TaskBook(path).Find(entry.Id).EventId);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public async Task DeniedNotificationsStillSaveCalendarAndAllowRetry()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            string path = Path.Combine(dir.FullName, "tasks.json");
            var book = new TaskBook(path);
            var task = book.Add("Collect keys", TaskProfile.Simple);
            book.SetSchedule(task.Id, new(DateTimeOffset.UtcNow.AddDays(1), [5], "personal"));
            var reminders = new Device { Access = SchedulingAccess.Denied };
            var calendars = new Device();
            var sync = new TaskScheduling(book, reminders, calendars);
            await Assert.ThrowsAsync<InvalidOperationException>(() => sync.ApplyAsync(task.Id));
            Assert.Equal("event-1", new TaskBook(path).Find(task.Id).EventId);
            Assert.Empty(reminders.Pending);
            reminders.Access = SchedulingAccess.Granted;
            await sync.ApplyAsync(task.Id);
            Assert.Single(reminders.Pending);
            Assert.Equal("event-1", calendars.LastUpdated);
        }
        finally { dir.Delete(true); }
    }

    private sealed class Device : ILocalNotifications, ICalendarEvents
    {
        public Dictionary<string, LocalReminder> Pending { get; } = [];
        public string? LastUpdated, Removed;
        public SchedulingAccess Access = SchedulingAccess.Granted;
        public Task<SchedulingAccess> RequestAccessAsync() => Task.FromResult(Access);
        public Task ScheduleAsync(LocalReminder reminder) { Pending[reminder.Id] = reminder; return Task.CompletedTask; }
        public Task CancelAsync(string id) { Pending.Remove(id); return Task.CompletedTask; }
        public IAsyncEnumerable<string> ReadActivationsAsync(CancellationToken token) => throw new NotSupportedException();
        public Task<IReadOnlyList<WritableCalendar>> GetWritableCalendarsAsync() =>
            Task.FromResult<IReadOnlyList<WritableCalendar>>([new("personal", "Personal")]);
        public Task<string> SaveAsync(CalendarAppointment appointment, string? eventId)
        {
            LastUpdated = eventId;
            return Task.FromResult(eventId ?? "event-1");
        }
        public Task RemoveAsync(string eventId) { Removed = eventId; return Task.CompletedTask; }
    }
}
