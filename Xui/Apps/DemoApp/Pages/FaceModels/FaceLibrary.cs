using Xui.Core.Canvas;
using Xui.Core.UI;
using Xui.Core.UI.Layout;
using Xui.ToolKit.UI.Widgets;
using static Xui.Apps.DemoApp.Pages.Layout.LayoutPreviewStyle;

namespace Xui.Apps.DemoApp.Pages.FaceModels;

/// <summary>Local model library. Saving and exporting each require a separate user action.</summary>
public sealed class FaceLibrary(string directory, Action capture, Action<string> export, Action<Action> post) : Border
{
    private static Button ActionButton(string title, Action run, ButtonVariant variant = ButtonVariant.Filled,
        ColorRole role = ColorRole.Primary) => new()
    {
        Text = title, Id = "FaceModels." + title.Replace(" ", ""), MinimumHeight = 46,
        HorizontalAlignment = HorizontalAlignment.Stretch, Clicked = run, Variant = variant, Role = role
    };

    private static FlexBox Rows() => new() { FlexDirection = FlexBox.Direction.Column, RowGap = 12, Margin = 16 };

    private static FlexBox Pair(Button first, Button second)
    {
        var row = new FlexBox { ColumnGap = 10 };
        first[FlexBox.Grow] = second[FlexBox.Grow] = 1;
        first[FlexBox.Basis] = second[FlexBox.Basis] = 0;
        row.Add(first); row.Add(second);
        return row;
    }

    private static Label Caption(string text) => Text(text, 14, color: Muted);
    private static string TitleFor(FileInfo file) => file.LastWriteTime.ToString("dd MMM yyyy · HH:mm:ss");

    public void Home(string? message = null, bool expanded = false)
    {
        var rows = Rows();
        rows.Add(Text("Face models", 24, FontWeight.SemiBold));
        rows.Add(Caption("Three views · five depth frames each"));
        rows.Add(ActionButton("Capture model", capture));
        rows.Add(ActionButton("Load model", () => Home(expanded: true), ButtonVariant.Outline));
        if (message is not null) rows.Add(Text(message, 14, color: Teal));
        if (expanded)
        {
            var list = new VerticalStack();
            try
            {
                if (Directory.Exists(directory))
                foreach (var file in new DirectoryInfo(directory).EnumerateFiles("*.xuiface").OrderByDescending(f => f.LastWriteTimeUtc))
                {
                    var item = new VerticalStack { Margin = (10, 0) };
                    item.Add(Text(TitleFor(file), 16, FontWeight.SemiBold));
                    item.Add(Caption($"{file.Length / 1048576d:F1} MB · on this device"));
                    var buttons = Pair(ActionButton("Load", () => Read(file.FullName), ButtonVariant.Outline),
                        ActionButton("Delete", () => Confirm(file), ButtonVariant.Text, ColorRole.Error));
                    buttons.Margin = (8, 0, 0, 0);
                    item.Add(buttons);
                    list.Add(item);
                }
                if (list.Count == 0) list.Add(Caption("No models saved on this device yet."));
            }
            catch (Exception e) when (FileError(e)) { list.Add(Caption("Couldn’t open the model library.")); }
            var scroll = new ScrollView { Content = list };
            scroll[FlexBox.Grow] = 1; scroll[FlexBox.Basis] = 0;
            rows.Add(scroll);
        }
        else
        {
            var note = new VerticalStack();
            note.Add(Text("Saved only when you choose", 15, FontWeight.SemiBold));
            note.Add(Caption("Review the frames before saving."));
            note.Add(Caption("Depth and color may include the room."));
            rows.Add(Surface(note, PaleBlue));
        }
        Content = rows;
    }

    private void Confirm(FileInfo file)
    {
        var rows = Rows();
        rows.Add(Text("Delete this model?", 22, FontWeight.SemiBold));
        rows.Add(Text(TitleFor(file), 16));
        rows.Add(Caption("This removes all 15 frames from this device."));
        rows.Add(Caption("You can’t undo this action."));
        rows.Add(ActionButton("Delete model", () =>
        {
            try { file.Delete(); Home("Model deleted.", true); }
            catch (Exception e) when (FileError(e)) { Home("Couldn’t delete this model.", true); }
        }, ButtonVariant.Filled, ColorRole.Error));
        rows.Add(ActionButton("Cancel", () => Home(expanded: true), ButtonVariant.Outline));
        Content = rows;
    }

    private static bool FileError(Exception e) => e is IOException or InvalidDataException or UnauthorizedAccessException;

    private async void Read(string file)
    {
        var busy = Text("Loading model…", 16);
        Content = busy;
        try
        {
            var model = await Task.Run(() => FaceModelFile.Load(file)).ConfigureAwait(false);
            post(() => { if (Content == busy) Review(model, file); });
        }
        catch (Exception e) when (FileError(e))
        {
            post(() => { if (Content == busy) Home("Unreadable or unsupported model file.", true); });
        }
    }

    private async void Save(FaceModel model, int index)
    {
        var busy = Text("Saving model on this device…", 16);
        Content = busy;
        try
        {
            var file = await Task.Run(() => FaceModelFile.Save(directory, model)).ConfigureAwait(false);
            post(() => { if (Content == busy) Review(model, file, index); });
        }
        catch (Exception e) when (FileError(e))
        {
            post(() => { if (Content == busy) Review(model, null, index, "Save failed. Check free space and retry."); });
        }
    }

    public void Review(FaceModel model, string? path = null, int index = 0, string? error = null)
    {
        if (GetService(typeof(IImage)) is not IImage image) { Home("Point viewer unavailable."); return; }
        var rows = Rows();
        var label = Text("", 18, FontWeight.SemiBold);
        var details = Caption("");
        var viewer = new FaceFrameView(image, model.Frames[index]);
        viewer[FlexBox.Grow] = 1; viewer[FlexBox.Basis] = 0;
        void Select(int i)
        {
            index = (i + model.Frames.Length) % model.Frames.Length;
            var frame = model.Frames[index];
            string side = (index / FaceModel.PerView) switch { 0 => "Front", 1 => "Left", _ => "Right" };
            label.Text = $"{side} · frame {index % FaceModel.PerView + 1} of 5";
            details.Text = $"{frame.Width} × {frame.Height} depth · {frame.Samples.Length:N0} points";
            viewer.Show(frame);
        }
        Select(index);
        rows.Add(label); rows.Add(details); rows.Add(viewer);
        rows.Add(Pair(ActionButton("Previous", () => Select(index - 1), ButtonVariant.Outline),
            ActionButton("Next", () => Select(index + 1), ButtonVariant.Outline)));
        rows.Add(Caption(error ?? (path is null ? "Depth and color include the background." :
            $"Saved on this device · .xuiface v{FaceModelFile.Version}")));
        rows.Add(path is null ? ActionButton("Save model", () => Save(model, index)) :
            ActionButton("Export to Files", () => export(path)));
        rows.Add(ActionButton(path is null ? "Discard and return" : "Back to models", () => Home(expanded: path is not null), ButtonVariant.Text));
        Content = rows;
    }
}
