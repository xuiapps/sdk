using Xui.Core.Canvas;
using GridLayout = Xui.Core.UI.Layout.Grid;
using Xui.ToolKit.UI.Services;
using System.Collections.Immutable;
using System.Globalization;
using Xui.Core.UI;
using Xui.ToolKit.UI.Widgets;

namespace Xui.Apps.DemoApp.Pages.Tasks;

public sealed class TasksExample : Example
{
    private static readonly Lazy<TaskBook> Shared = new(() => new TaskBook(TaskBook.DefaultPath));
    private readonly TaskBook book;
    private readonly VerticalStack panel = new() { MaximumWidth = 540, Margin = 16 };

    public TasksExample() : this(Shared.Value) { }

    public TasksExample(TaskBook book)
    {
        this.book = book;
        Title = "Tasks";
        Content = new ScrollView { Direction = ScrollDirection.Vertical, Content = panel };
        ShowLists();
    }

    internal void OpenTask(Guid id)
    {
        if (book.Entries.Any(e => e.Id == id)) Detail(id);
        else { ShowLists(); Label("This task has been deleted."); }
    }

    private ICalendarEvents? Calendars => GetService(typeof(ICalendarEvents)) as ICalendarEvents;
    private ILocalNotifications? Notifications => GetService(typeof(ILocalNotifications)) as ILocalNotifications;
    private Task Sync(Guid id) => new TaskScheduling(book, Notifications, Calendars).ApplyAsync(id);

    private bool working;
    private void Run(Func<Task> action, Label error)
    {
        if (working) return;
        working = true;
        Finish();

        async void Finish()
        {
            try { await action(); }
            catch (Exception ex) { error.Text = ex.Message; }
            finally { working = false; }
        }
    }

    private void Start(string title, string? context = null, Action? back = null)
    {
        while (panel.Count > 0) panel.Remove(panel[panel.Count - 1]);
        if (back != null) panel.Add(new Button { Text = "‹   My tasks", MinimumHeight = 44, Variant = ButtonVariant.Text, Clicked = back });
        if (context != null) Label(context);
        panel.Add(new Label { Text = title, FontFamily = "Inter", FontSize = 32,
            FontWeight = FontWeight.SemiBold, Margin = (8, 0) });
    }

    private void Label(string text) => panel.Add(new Label { Text = text, FontFamily = "Inter", FontSize = 15, FontWeight = FontWeight.SemiBold, Margin = (8, 0) });

    private void ActionButton(string text, Action action, bool primary = false) => panel.Add(new Button
    {
        Text = text, Clicked = () => { if (!working) action(); }, MinimumHeight = 44, Margin = (3, 0), HorizontalAlignment = HorizontalAlignment.Stretch, CornerRadius = 10,
        Variant = primary ? ButtonVariant.Filled : ButtonVariant.Outline
    });

    private TextBox Field(string label, string value = "")
    {
        Label(label);
        var field = new TextBox { Text = value, FontSize = 18, MinimumHeight = 44 };
        panel.Add(field);
        return field;
    }

    private bool todayOnly;

    private void ShowLists()
    {
        Start(todayOnly ? "Today" : "My tasks");
        ActionButton(todayOnly ? "Show all tasks" : "Show today’s tasks", () => { todayOnly = !todayOnly; ShowLists(); });
        ActionButton("+  Add task", () => EditTask(null, TaskProfile.Simple), true);
        foreach (bool done in new[] { false, true })
        {
            var entries = book.Entries.Where(e => e.Done == done && (!todayOnly || e.Schedule?.Due.LocalDateTime.Date == DateTime.Today)).ToArray();
            if (entries.Length == 0) continue;
            Label(done ? "Completed" : "Open");
            foreach (var e in entries)
                ActionButton(e.Title, () => Detail(e.Id));
        }
    }

    private void EditTask(TaskEntry? entry, TaskProfile profile, string draft = "")
    {
        Start(entry == null ? "New task" : "Rename task");
        var name = Field("Task name", entry?.Title ?? draft);
        if (entry == null)
        {
            Label("Profile");
            foreach (var option in Enum.GetValues<TaskProfile>())
                ActionButton(option.ToString(), () => EditTask(null, option, name.Text), option == profile);
        }
        var error = new Label();
        panel.Add(error);
        ActionButton("Save task", () =>
        {
            if (string.IsNullOrWhiteSpace(name.Text)) { error.Text = "Enter a task name."; return; }
            if (entry == null) Detail(book.Add(name.Text, profile).Id);
            else Run(async () => { book.Rename(entry.Id, name.Text); await Sync(entry.Id); Detail(entry.Id); }, error);
        }, true);
        ActionButton("Cancel", () => { if (entry != null) Detail(entry.Id); else ShowLists(); });
    }

    private void Detail(Guid id, Guid? undoStep = null)
    {
        var entry = book.Find(id);
        Start(entry.Title, entry.Profile.ToString(), ShowLists);
        if (undoStep is Guid changed)
            ActionButton("Undo item change", () => { book.ToggleStep(id, changed); Detail(id); });
        if (entry.Profile != TaskProfile.Simple)
        {
            bool shopping = entry.Profile == TaskProfile.Shopping;
            int complete = entry.Steps.Count(s => s.Done);
            var progress = new GridLayout { TemplateColumns = [GridLayout.TrackSize.Fr(Math.Max(1, complete)),
                GridLayout.TrackSize.Fr(Math.Max(1, entry.Steps.Length - complete))], TemplateRows = [GridLayout.TrackSize.Px(4)], MinimumHeight = 4, MaximumHeight = 4 };
            if (complete > 0) progress.Add(new Border { BackgroundColor = new(0x4156B8FF), MinimumHeight = 4, CornerRadius = 2,
                [GridLayout.ColumnSpan] = complete == entry.Steps.Length ? 2 : 1 });
            panel.Add(new Border { BackgroundColor = new(0xEDF0FFFF), Padding = 14, CornerRadius = 12,
                Content = new VerticalStack { Content = [
                    new Label { Text = $"{complete} of {entry.Steps.Length} {(shopping ? "packed" : "done")}",
                        TextColor = new(0x26366AFF), FontSize = 16, FontWeight = FontWeight.SemiBold, Margin = (0, 0, 9, 0) },
                    new Border { BackgroundColor = new(0xD4DAF4FF), CornerRadius = 2, Content = progress }
                ] } });
            foreach (var group in entry.Steps.GroupBy(s => s.Done ? (shopping ? "Packed" : "Done")
                : shopping && s.Aisle.Length > 0 ? s.Aisle : "To do").OrderBy(g => g.First().Done))
            {
                Label(group.Key);
                foreach (var s in group)
                {
                    var row = new GridLayout { TemplateColumns = [GridLayout.TrackSize.Fr(1), GridLayout.TrackSize.Px(60)],
                        ColumnGap = 6, MinimumHeight = 50, TemplateRows = [GridLayout.TrackSize.Px(50)] };
                    row.Add(new Button { Text = (s.Done ? "✓  " : "○  ") + s.Title + "  " + s.Quantity,
                        MinimumHeight = 44, HorizontalAlignment = HorizontalAlignment.Stretch, Variant = ButtonVariant.Outline,
                        Clicked = () => { book.ToggleStep(id, s.Id); Detail(id, s.Id); } });
                    row.Add(new Button { Text = "Edit", MinimumHeight = 44, Variant = ButtonVariant.Text,
                        Clicked = () => EditStep(entry, s) });
                    panel.Add(row);
                }
            }
            ActionButton("+  Add item", () => EditStep(entry, null), true);
        }
        var status = new Label();
        panel.Add(status);
        ActionButton(entry.Schedule == null ? "Schedule…" : entry.Schedule.Due.ToLocalTime().ToString("g"), () => Schedule(entry));
        ActionButton(entry.Done ? "Reopen task" : "Complete task", () => Run(async () => { if (book.Find(id).Done == entry.Done) book.Toggle(id); await Sync(id); ShowLists(); }, status));
        ActionButton("Manage task…", () => Manage(entry));
    }

    private void Manage(TaskEntry entry)
    {
        Guid id = entry.Id;
        Start("Manage task");
        Label(entry.Title);
        ActionButton("Back to task", () => Detail(id));
        ActionButton("Rename task", () => EditTask(entry, entry.Profile));
        ActionButton("Delete task…", () =>
        {
            Start("Delete " + entry.Title + "?");
            var error = new Label();
            panel.Add(error);
            ActionButton("Delete", () => Run(async () =>
            {
                book.SetSchedule(id, null);
                await Sync(id);
                book.Remove(id);
                ShowLists();
            }, error));
            ActionButton("Keep task", () => Detail(id), true);
        });
    }

    private void Schedule(TaskEntry entry)
    {
        Start("Schedule");
        Label(entry.Title);
        var due = Field("Due · local time (YYYY-MM-DD HH:mm)",
            (entry.Schedule?.Due.ToLocalTime() ?? DateTimeOffset.Now.AddHours(1)).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
        var leads = Field("Reminders · minutes before, separated by commas",
            entry.Schedule == null ? "" : string.Join(", ", entry.Schedule.MinutesBefore));
        string? calendarId = entry.Schedule?.CalendarId;
        var calendarState = new Label { Text = calendarId == null ? "Calendar off" : "Calendar linked" };
        panel.Add(calendarState);
        var error = new Label();
        panel.Add(error);
        if (Calendars is { } calendars)
        {
            var choices = new VerticalStack();
            panel.Add(choices);
            ActionButton("Choose calendar", () => Run(async () =>
            {
                if (await calendars.RequestAccessAsync() != SchedulingAccess.Granted)
                    throw new InvalidOperationException("Calendar access was declined.");
                var available = await calendars.GetWritableCalendarsAsync();
                while (choices.Count > 0) choices.Remove(choices[choices.Count - 1]);
                if (available.Count == 0) error.Text = "No writable calendars on this device.";
                foreach (var c in available) choices.Add(new Button { Text = c.Name, MinimumHeight = 44,
                    Clicked = () => { calendarId = c.Id; calendarState.Text = c.Name; } });
            }, error));
            ActionButton("Turn calendar off", () => { calendarId = null; calendarState.Text = "Calendar off"; });
        }
        ActionButton("Save schedule", () => Run(async () =>
        {
            if (!DateTime.TryParseExact(due.Text.Trim(), "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var local) || TimeZoneInfo.Local.IsInvalidTime(local))
                throw new FormatException("Enter a valid local date and time.");
            var offsets = ImmutableArray.CreateBuilder<int>();
            foreach (var part in leads.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (!int.TryParse(part, out var minutes) || minutes < 0 || minutes > 525600)
                    throw new FormatException("Enter reminder minutes between 0 and 525600.");
                if (!offsets.Contains(minutes)) offsets.Add(minutes);
            }
            book.SetSchedule(entry.Id, new TaskSchedule(new DateTimeOffset(local), offsets.ToImmutable(), calendarId));
            await Sync(entry.Id);
            Detail(entry.Id);
        }, error), true);
        if (entry.Schedule != null) ActionButton("Remove schedule", () => Run(async () =>
        {
            book.SetSchedule(entry.Id, null);
            await Sync(entry.Id);
            Detail(entry.Id);
        }, error));
        ActionButton("Back to task", () => Detail(entry.Id));
    }

    private void EditStep(TaskEntry entry, TaskStep? step)
    {
        Start(step == null ? "Add item" : "Edit item");
        var title = Field("Item", step?.Title ?? "");
        bool shopping = entry.Profile == TaskProfile.Shopping;
        var quantity = shopping ? Field("Quantity", step?.Quantity ?? "") : null;
        var aisle = shopping ? Field("Aisle", step?.Aisle ?? "") : null;
        var error = new Label();
        panel.Add(error);
        ActionButton("Save item", () =>
        {
            if (string.IsNullOrWhiteSpace(title.Text)) { error.Text = "Enter an item name."; return; }
            if (step == null) book.AddStep(entry.Id, title.Text, quantity?.Text ?? "", aisle?.Text ?? "");
            else book.EditStep(entry.Id, step.Id, title.Text, quantity?.Text ?? "", aisle?.Text ?? "");
            Detail(entry.Id);
        }, true);
        if (step != null && entry.Profile == TaskProfile.Checklist)
        {
            int index = entry.Steps.IndexOf(step);
            if (index > 0) ActionButton("Move earlier", () => { book.MoveStep(entry.Id, step.Id, -1); Detail(entry.Id); });
            if (index + 1 < entry.Steps.Length) ActionButton("Move later", () => { book.MoveStep(entry.Id, step.Id, 1); Detail(entry.Id); });
        }
        if (step != null) ActionButton("Remove item", () => { book.RemoveStep(entry.Id, step.Id); Detail(entry.Id); });
        ActionButton("Cancel", () => Detail(entry.Id));
    }
}
