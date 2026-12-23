using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using UsbHelper.App.Resources;

namespace UsbHelper.App;

/// <summary>Asked when the user stops the tests: free notes about what they noticed, for the report.</summary>
public sealed class TestNotesDialog : InAppDialog
{
    private TestNotesDialog()
    {
        Title = Strings.TestsNotesTitle;
        Width = 420;
        var box = new TextBox { AcceptsReturn = true, TextWrapping = Avalonia.Media.TextWrapping.Wrap, MinHeight = 90 };
        var save = new Button { Content = Strings.TestsNotesSave, IsDefault = true };
        var skip = new Button { Content = Strings.TestsNotesSkip, IsCancel = true };
        save.Click += (_, _) => Close(box.Text);
        skip.Click += (_, _) => Close(null);
        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 8,
            Children =
            {
                new TextBlock { Text = Strings.TestsNotesPrompt, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                box,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Children = { skip, save },
                },
            },
        };
    }

    /// <summary>Shows the dialog over <paramref name="owner"/>; the notes, or null when skipped or closed.</summary>
    public static Task<string?> Ask(Visual owner) => new TestNotesDialog().ShowDialog<string>(owner);
}
