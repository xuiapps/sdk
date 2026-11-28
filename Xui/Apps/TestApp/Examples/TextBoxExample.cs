using Xui.Core.UI;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Apps.TestApp.Desktop;
using NFloat = System.Runtime.InteropServices.NFloat;
using Xui.Core.UI.Input;

namespace Xui.Apps.TestApp.Examples;

public class TextBoxExample : Example, IDesktopExamplePresentation
{
    private bool desktop;
    private ScrollView? desktopScroll;
    public override int Count => desktopScroll is null ? base.Count : 1;
    public override View this[int index] => desktopScroll is not null
        ? index == 0 ? desktopScroll : throw new IndexOutOfRangeException()
        : base[index];
    public void UseDesktopPresentation()
    {
        if (desktop) return;
        desktop = true;
        var form = Content!;
        RemoveProtectedChild(form);
        desktopScroll = new ScrollView { Id = "DesktopTextInputScroll", Content = form };
        AddProtectedChild(desktopScroll);
        Invalidate();
    }

    private static NFloat FormWidth(NFloat width) => NFloat.Max(1, NFloat.Min(440, width - 48));
    private static NFloat FormTop(NFloat height) => NFloat.Max(24, (height - 400) / 2);

    protected override Size MeasureCore(Size available, IMeasureContext context)
    {
        if (!desktop) return base.MeasureCore(available, context);
        desktopScroll?.Measure((FormWidth(available.Width), NFloat.Max(1, available.Height - FormTop(available.Height) - 96)), context);
        return available;
    }

    protected override void ArrangeCore(Rect rect, IMeasureContext context)
    {
        if (!desktop) { base.ArrangeCore(rect, context); return; }
        var width = FormWidth(rect.Width);
        var top = FormTop(rect.Height);
        desktopScroll?.Arrange((rect.X + (rect.Width - width) / 2, rect.Y + top + 80, width, NFloat.Max(1, rect.Height - top - 96)), context);
    }

    protected override void RenderCore(IContext ctx)
    {
        if (desktop)
        {
            var x = Frame.X + (Frame.Width - FormWidth(Frame.Width)) / 2 + 10;
            var y = Frame.Y + FormTop(Frame.Height);
            DesktopStyle.Text(ctx, "TEXT INPUT", (x, y), 10, DesktopStyle.Accent, FontWeight.SemiBold);
            DesktopStyle.Text(ctx, "Your details", (x, y + 24), 24, weight: FontWeight.SemiBold);
            DesktopStyle.Text(ctx, "Click to edit. Use Tab to move between fields.", (x, y + 58), 12, DesktopStyle.Muted);
        }
        base.RenderCore(ctx);
    }

    public TextBoxExample()
    {
        Title = "Text Input";
        Content = new VerticalStack
        {
            Margin = 8,
            Content =
            [
                new Label { Text = "Name:", FontFamily = "Inter", Margin = (4, 2) },
                new TextBox { Id = "NameBox", Text = "", FontFamily = "Inter", Margin = (4, 2),
                    InputOptions = new(ContentType: TextInputContentType.Name, ReturnAction: TextInputAction.Next) },

                new Label { Text = "Password:", FontFamily = "Inter", Margin = (4, 2) },
                new TextBox { Id = "PasswordBox", Text = "", IsPassword = true, FontFamily = "Inter", Margin = (4, 2),
                    InputOptions = new(ContentType: TextInputContentType.Password, ReturnAction: TextInputAction.Next) },

                new Label { Text = "Number:", FontFamily = "Inter", Margin = (4, 2) },
                new TextBox { Id = "NumberBox", Text = "0", FontFamily = "Inter", Margin = (4, 2),
                    InputOptions = new(Keyboard: TextInputKeyboard.Decimal, ReturnAction: TextInputAction.Next),
                    InputFilter = c => char.IsAsciiDigit(c) || c == '.' },

                new Label { Text = "Color (hex):", FontFamily = "Inter", Margin = (4, 2) },
                new TextBox { Id = "ColorBox", Text = "#FF0000", FontFamily = "Inter", Margin = (4, 2),
                    InputOptions = new(Keyboard: TextInputKeyboard.Ascii, ReturnAction: TextInputAction.Done),
                    InputFilter = c => char.IsAsciiHexDigit(c) || c == '#' },
            ]
        };
    }
}
