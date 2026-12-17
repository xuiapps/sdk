using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Xui.Apps.DemoApp.Pages.Tasks;

public enum TaskProfile { Simple, Checklist, Shopping }

public sealed record TaskStep(Guid Id, string Title, string Quantity = "", string Aisle = "", bool Done = false);

public sealed record TaskSchedule(DateTimeOffset Due, ImmutableArray<int> MinutesBefore, string? CalendarId);

public sealed record TaskEntry(Guid Id, string Title, TaskProfile Profile, ImmutableArray<TaskStep> Steps, bool Done = false,
    TaskSchedule? Schedule = null, string? EventId = null, ImmutableArray<int> ScheduledOffsets = default);

[JsonSerializable(typeof(ImmutableArray<TaskEntry>))]
internal partial class TaskBookJson : JsonSerializerContext { }

/// <summary>One instance per task file, shared by the app's windows.</summary>
public sealed class TaskBook
{
    internal static string DefaultPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Xui", "Tasks", "tasks.json");
    private readonly string path;
    public ImmutableArray<TaskEntry> Entries { get; private set; }

    public TaskBook(string path)
    {
        this.path = Path.GetFullPath(path);
        try
        {
            using var stream = File.OpenRead(this.path);
            Entries = JsonSerializer.Deserialize(stream, TaskBookJson.Default.ImmutableArrayTaskEntry);
        }
        catch (FileNotFoundException) { Entries = []; }
        catch (DirectoryNotFoundException) { Entries = []; }
    }

    public TaskEntry Add(string title, TaskProfile profile)
    {
        var entry = new TaskEntry(Guid.NewGuid(), Name(title), profile, [], ScheduledOffsets: []);
        Save(Entries.Add(entry));
        return entry;
    }

    public void SetSchedule(Guid id, TaskSchedule? schedule) => Change(id, entry => entry with { Schedule = schedule });
    internal void RememberEvent(Guid id, string? eventId) => Change(id, entry => entry with { EventId = eventId });
    internal void RememberOffsets(Guid id, ImmutableArray<int> offsets) => Change(id, entry => entry with { ScheduledOffsets = offsets });
    public void Rename(Guid id, string title) => Change(id, entry => entry with { Title = Name(title) });
    public void Toggle(Guid id) => Change(id, entry => entry with { Done = !entry.Done });
    public void Remove(Guid id) => Save(Entries.Remove(Find(id)));
    public TaskEntry Find(Guid id) => Entries.First(entry => entry.Id == id);

    public void AddStep(Guid id, string title, string quantity = "", string aisle = "") =>
        Change(id, entry => entry.Profile == TaskProfile.Simple
            ? throw new InvalidOperationException("Choose a checklist or shopping task to add items.")
            : entry with { Steps = entry.Steps.Add(new(Guid.NewGuid(), Name(title), quantity.Trim(), aisle.Trim())) });

    public void ToggleStep(Guid id, Guid stepId) => ChangeStep(id, stepId, step => step with { Done = !step.Done });
    public void EditStep(Guid id, Guid stepId, string title, string quantity, string aisle) =>
        ChangeStep(id, stepId, step => step with { Title = Name(title), Quantity = quantity.Trim(), Aisle = aisle.Trim() });

    public void MoveStep(Guid id, Guid stepId, int direction) => Change(id, entry =>
    {
        var step = entry.Steps.First(s => s.Id == stepId);
        int start = entry.Steps.IndexOf(step);
        int end = Math.Clamp(start + Math.Sign(direction), 0, entry.Steps.Length - 1);
        return entry with { Steps = entry.Steps.RemoveAt(start).Insert(end, step) };
    });

    public void RemoveStep(Guid id, Guid stepId) => Change(id, entry =>
        entry with { Steps = entry.Steps.Remove(entry.Steps.First(step => step.Id == stepId)) });

    private void ChangeStep(Guid id, Guid stepId, Func<TaskStep, TaskStep> edit) => Change(id, entry =>
    {
        var previous = entry.Steps.First(step => step.Id == stepId);
        return entry with { Steps = entry.Steps.Replace(previous, edit(previous)) };
    });

    private void Change(Guid id, Func<TaskEntry, TaskEntry> edit)
    {
        var previous = Find(id);
        Save(Entries.Replace(previous, edit(previous)));
    }

    private static string Name(string value) => string.IsNullOrWhiteSpace(value)
        ? throw new ArgumentException("Enter a name.", nameof(value)) : value.Trim();

    private void Save(ImmutableArray<TaskEntry> next)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + ".tmp";
        using (var stream = File.Create(temporary))
        {
            JsonSerializer.Serialize(stream, next, TaskBookJson.Default.ImmutableArrayTaskEntry);
            stream.Flush(flushToDisk: true);
        }
        File.Move(temporary, path, overwrite: true);
        Entries = next;
    }
}
