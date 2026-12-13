using Xui.Core.Abstract.Events;
using Xui.Core.Canvas;
using Xui.Core.UI;
using Xui.ToolKit.UI.Design;
using Xui.ToolKit.UI.Widgets;
using GridLayout = Xui.Core.UI.Layout.Grid;

namespace Xui.Apps.DemoApp.Pages.Calculator;

public sealed class CalculatorExample : Example
{
    private readonly CalculatorState state = new();
    private readonly VerticalStack panel = new() { MaximumWidth = 448, Margin = 12 };
    private readonly Label formula = new() { HorizontalAlignment = HorizontalAlignment.Right, FontFamily = "Inter", FontSize = 15, TextColor = new(0xE2D6F3FF) };
    private readonly Label value = new() { Id = "Calculator.Result", HorizontalAlignment = HorizontalAlignment.Right, FontFamily = "Inter", FontSize = 36, FontWeight = FontWeight.SemiBold, TextColor = Colors.White };
    private readonly Border readout;
    private bool scientific;
    public override bool Focusable => true;

    public CalculatorExample()
    {
        Title = "Calculator";
        readout = new Border
        {
            BackgroundColor = new(0x352944FF), CornerRadius = 16, Padding = 16, Margin = (8, 0),
            Content = new VerticalStack { Content = [formula, value] }
        };
        Content = new ScrollView { Direction = ScrollDirection.Vertical, Content = panel };
        BuildPanel();
    }

    private void BuildPanel()
    {
        while (panel.Count > 0) panel.Remove(panel[panel.Count - 1]);
        var modes = KeyGrid(2, 1);
        modes.Add(Key("Simple", () => SetMode(false), !scientific));
        modes.Add(Key("Scientific", () => SetMode(true), scientific));
        panel.Add(modes);
        panel.Add(readout);
        if (scientific)
        {
            var functions = KeyGrid(4, 3);
            foreach (string key in new[] { "sin", "cos", "tan", "Angle", "ln", "log", "√", "^", "π", "e", "(", ")" })
            {
                var button = Key(key == "Angle" ? AngleLabel : key, () => Press(key));
                if (key == "Angle") angleButton = button;
                functions.Add(button);
            }
            functions.Margin = (0, 0, 6, 0);
            panel.Add(functions);
        }
        var keypad = KeyGrid(4, 5);
        foreach (string key in new[] { "AC", "⌫", "%", "÷", "7", "8", "9", "×", "4", "5", "6", "−", "1", "2", "3", "+", "0", ".", "=" })
        {
            var button = Key(key, () => Press(key), key == "=");
            if (key is "0" or "." or "=")
            {
                button[GridLayout.RowStart] = 5;
                button[GridLayout.ColumnStart] = key switch { "0" => 1, "." => 3, _ => 4 };
                if (key == "0") button[GridLayout.ColumnSpan] = 2;
            }
            if (key is "÷" or "×" or "−" or "+") button.Role = ColorRole.Secondary;
            keypad.Add(button);
        }
        panel.Add(keypad);
        UpdateDisplay();
    }

    private Button? angleButton;
    private string AngleLabel => state.Degrees ? "DEG" : "RAD";
    private static GridLayout KeyGrid(int columns, int rows) => new()
    {
        TemplateColumns = Enumerable.Repeat(GridLayout.TrackSize.Fr(1), columns).ToArray(),
        TemplateRows = Enumerable.Repeat(GridLayout.TrackSize.Px(46), rows).ToArray(),
        ColumnGap = 6, RowGap = 6, MinimumHeight = rows * 52 - 6,
    };

    private static Button Key(string label, Action click, bool filled = false) => new()
    {
        Id = $"Calculator.{label}", Text = label, Clicked = click, FontSize = 17,
        Variant = filled ? ButtonVariant.Filled : ButtonVariant.Outline, CornerRadius = 10,
        VerticalAlignment = VerticalAlignment.Stretch, HorizontalAlignment = HorizontalAlignment.Stretch
    };

    private void SetMode(bool enabled)
    {
        if (scientific == enabled) return;
        scientific = enabled;
        angleButton = null;
        BuildPanel();
        Focus();
    }

    private void Press(string key)
    {
        state.Press(key);
        UpdateDisplay();
        Focus();
    }

    private void UpdateDisplay()
    {
        formula.Text = state.Expression.Length <= 28 ? state.Expression : "…" + state.Expression[^27..];
        value.Text = state.Display;
        value.FontSize = state.Display.Length > 12 ? 24 : 36;
        if (angleButton != null) angleButton.Text = AngleLabel;
    }

    public override void OnChar(ref KeyEventRef e)
    {
        string? key = e.Character switch
        {
            '*' => "×", '/' => "÷", '-' => "−", >= '0' and <= '9' or '.' or '+' or '%' or '=' => e.Character.ToString(),
            '(' or ')' or '^' when scientific => e.Character.ToString(), _ => null
        };
        if (key == null) { base.OnChar(ref e); return; }
        Press(key);
        e.Handled = true;
    }

    public override void OnKeyDown(ref KeyEventRef e)
    {
        string? key = e.Key switch { VirtualKey.Return => "=", VirtualKey.Back => "⌫", VirtualKey.Escape => "AC", _ => null };
        if (key == null) { base.OnKeyDown(ref e); return; }
        Press(key);
        e.Handled = true;
    }
}
