namespace Xui.Apps.DemoApp.Docs.TextInput;

#region EditingRecipe
using Xui.Core.UI.Input;

public static class EditingRecipe
{
    public static string ReplaceWord()
    {
        var editor = new TextEditingState { Text = "Hello, Gigi" };
        editor.Selection = new TextRange(7, 11);
        editor.Insert("Xui");
        return editor.Text; // Hello, Xui
    }

    public static string DeleteOneGrapheme()
    {
        var editor = new TextEditingState { Text = "Cafe\u0301" };
        editor.DeleteBackward();
        return editor.Text; // Caf: e + the combining accent are removed together.
    }
}
#endregion
