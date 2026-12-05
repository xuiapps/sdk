using Xui.Core.UI;
using Xui.Apps.DemoApp.Desktop;
using Xui.Core.UI.Input;

namespace Xui.Apps.DemoApp.Examples;

public class TextBoxExample : Example, IDesktopExamplePresentation, IDesktopFullPage
{
    private View? desktopContent;
    public override int Count => desktopContent is null ? base.Count : 1;
    public override View this[int index] => desktopContent is not null
        ? index == 0 ? desktopContent : throw new IndexOutOfRangeException()
        : base[index];

    public void UseDesktopPresentation()
    {
        if (desktopContent is not null) return;
        var form = Content!;
        RemoveProtectedChild(form);
        desktopContent = new DesktopCenteredContent("KEYBOARD & EDITING", "Text Input",
            "Click to edit. Use Tab to move between fields.", form, "DesktopTextInputScroll", 440, headingInset: 10);
        AddProtectedChild(desktopContent);
        Invalidate();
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
