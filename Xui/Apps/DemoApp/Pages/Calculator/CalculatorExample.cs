using Xui.Apps.DemoApp.Pages.Business;
using Xui.ToolKit.UI.Mobile.Navigation;
using Xui.Core.Abstract.Events;
using Xui.Core.Canvas;
using Xui.Core.UI;
using Xui.Core.Math2D;
using NFloat = System.Runtime.InteropServices.NFloat;
using Xui.ToolKit.UI.Widgets;
using GridLayout = Xui.Core.UI.Layout.Grid;

namespace Xui.Apps.DemoApp.Pages.Calculator;

public sealed class CalculatorExample : Example, IBusinessExample
{
    private readonly CalculatorState state = new();
    private const int Gap = 6, Inset = 12, SwitchHeight = 46, ReadoutHeight = 92;

    private sealed class KeyPanel : GridLayout
    {
        // A vertical ScrollView measures with unlimited height. Give fractional
        // tracks the viewport height, or the minimum touch layout on short screens.
        protected override Size MeasureCore(Size available, IMeasureContext context) =>
            base.MeasureCore((available.Width, MinimumHeight), context);
    }

    private sealed class Mode(int rows) : ScrollView
    {
        public readonly KeyPanel Panel = new()
        {
            Margin = Inset, ColumnGap = Gap, RowGap = Gap,
            TemplateColumns = Enumerable.Repeat(GridLayout.TrackSize.Fr(1),4).ToArray(),
            TemplateRows = [SwitchHeight, ReadoutHeight, .. Enumerable.Repeat(GridLayout.TrackSize.Fr(1), rows)]
        };
        public readonly Label Formula = new() { HorizontalAlignment = HorizontalAlignment.Right, FontFamily = "Inter", FontSize = 15, TextColor = new(0xE2D6F3FF) };
        public readonly Label Value = new() { Id = "Calculator.Result", HorizontalAlignment = HorizontalAlignment.Right, FontFamily = "Inter", FontSize = 36, FontWeight = FontWeight.SemiBold, TextColor = Colors.White };
        protected override Size MeasureCore(Size available, IMeasureContext context)
        {
            var minimum = SwitchHeight + ReadoutHeight + (rows+1)*Gap + rows*44;
            Panel.MinimumHeight = NFloat.IsFinite(available.Height)
                ? NFloat.Max(minimum,available.Height-2*Inset) : minimum;
            return base.MeasureCore(available,context);
        }
    }

    private readonly Mode[] modes = [new(5), new(8)];
    private readonly TabView modesHost;
    private bool scientific => modesHost.SelectedIndex == 1;
    public override bool Focusable => true;

    public CalculatorExample()
    {
        Title = "Calculator";
        BuildPanel(modes[0], false);
        BuildPanel(modes[1], true);
        Content = modesHost = new TabView(2, i => modes[i]);
        modesHost.SelectionChanged += _ => Focus();
        UpdateDisplay();
    }

    private void BuildPanel(Mode mode, bool scientific)
    {
        mode.Content = mode.Panel;
        int cell = 0;
        void Place(View view, int span = 1)
        {
            view[GridLayout.RowStart] = cell / 4 + 1;
            view[GridLayout.ColumnStart] = cell % 4 + 1;
            view[GridLayout.ColumnSpan] = span;
            mode.Panel.Add(view);
            cell += span;
        }

        Place(Key("Simple", () => modesHost.SelectTab(0), ColorRole.Primary, !scientific),2);
        Place(Key("Scientific", () => modesHost.SelectTab(1), ColorRole.Primary, scientific),2);
        Place(new Border
        {
            BackgroundColor = new(0x352944FF), CornerRadius = 16, Padding = (12,16),
            Content = new VerticalStack { Content = [mode.Formula, mode.Value] }
        },4);

        if (scientific)
        {
            foreach (string key in new[] { "sin", "cos", "tan", "Angle", "ln", "log", "√", "^", "π", "e", "(", ")" })
            {
                var button = Key(key == "Angle" ? AngleLabel : key, () => Press(key), ColorRole.Tertiary);
                if (key == "Angle") angleButton = button;
                Place(button);
            }
        }

        foreach (string key in new[] { "AC", "⌫", "%", "÷", "7", "8", "9", "×", "4", "5", "6", "−", "1", "2", "3", "+", "0", ".", "=" })
        {
            var role = key switch
            {
                "⌫" => ColorRole.Error,
                "AC" => ColorRole.Warning,
                "÷" or "×" or "−" or "+" or "%" => ColorRole.Secondary,
                "=" => ColorRole.Primary,
                _ => ColorRole.Neutral
            };
            var button = Key(key, () => Press(key), role, key == "=");
            if (key == "⌫") button.Id = "Calculator.Delete";
            button.FontSize = key == "AC" ? 18 : 24;
            Place(button, key == "0" ? 2 : 1);
        }
    }

    private Button? angleButton;
    private string AngleLabel => state.Degrees ? "DEG" : "RAD";

    private static Button Key(string label, Action click, ColorRole role, bool filled = false) => new()
    {
        Id = $"Calculator.{label}", Text = label, Clicked = click, FontSize = 17, Role = role,
        Variant = filled ? ButtonVariant.Filled : ButtonVariant.Tonal, CornerRadius = 12,
        VerticalAlignment = VerticalAlignment.Stretch, HorizontalAlignment = HorizontalAlignment.Stretch
    };

    private void Press(string key)
    {
        state.Press(key);
        UpdateDisplay();
        Focus();
    }

    private void UpdateDisplay()
    {
        foreach (var mode in modes)
        {
            mode.Formula.Text = state.Expression.Length <= 28 ? state.Expression : "…" + state.Expression[^27..];
            mode.Value.Text = state.Display;
            mode.Value.FontSize = state.Display.Length > 12 ? 24 : 36;
        }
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
