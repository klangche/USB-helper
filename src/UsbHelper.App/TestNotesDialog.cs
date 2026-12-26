using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using UsbHelper.App.Resources;

namespace UsbHelper.App;

/// <summary>
/// Shown when the user stops the tests, or when the set time is reached: free notes about what they noticed, for the
/// report. A finished run also says how long it ran and what was found. No picture, only text.
/// </summary>
public sealed class TestNotesDialog : InAppDialog
{
    private TestNotesDialog(string? found)
    {
        Title = found == null ? Strings.TestsNotesTitle : Strings.TestsFinishedTitle;
        Width = 420;
        var box = new TextBox { AcceptsReturn = true, TextWrapping = Avalonia.Media.TextWrapping.Wrap, MinHeight = 90 };
        var save = new Button { Content = Strings.TestsNotesSave, IsDefault = true };
        var skip = new Button { Content = found == null ? Strings.TestsNotesSkip : Strings.TestsFinishedClose, IsCancel = true };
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
        if (found != null)
        {
            ((StackPanel)Content).Children.Insert(0, new ScrollViewer
            {
                MaxHeight = 240,
                Content = new TextBlock { Text = found, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
            });
        }
    }

    /// <summary>Shows the dialog over <paramref name="owner"/>; the notes, or null when skipped or closed.</summary>
    public static Task<string?> Ask(Visual owner, string? found = null) => new TestNotesDialog(found).ShowDialog<string>(owner);
}
