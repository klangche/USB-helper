using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using UsbHelper.App.Resources;
using UsbHelper.App.ViewModels;

namespace UsbHelper.App;

/// <summary>
/// The recording popup: the story to read, with Cancel (throws the recording away) and Stop recording (ends it, plays it
/// back and closes). A click outside, or Esc, closes only the popup; the recording goes on.
/// </summary>
public sealed class RecordDialog : InAppDialog
{
    private RecordDialog(AvTestsViewModel av)
    {
        Title = Strings.TestsRecordingTitle;
        Width = 460;
        ClosesOnClickOutside = true;
        var cancel = new Button { Content = Strings.TestsRecordingCancel };
        var stop = new Button { Content = Strings.TestsRecordingStop, IsDefault = true };
        cancel.Click += (_, _) =>
        {
            av.CancelRecording();
            Close();
        };
        stop.Click += (_, _) =>
        {
            av.StopRecording();
            Close();
        };
        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 8,
            Children =
            {
                new TextBlock { Text = Strings.TestsRecordingNote, TextWrapping = TextWrapping.Wrap, Opacity = 0.7, FontSize = 12 },
                new TextBlock { Text = Strings.TestsRecordStory, TextWrapping = TextWrapping.Wrap, FontStyle = FontStyle.Italic },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Children = { cancel, stop },
                },
            },
        };
    }

    /// <summary>Shows the popup over <paramref name="owner"/>; it completes when the popup closes.</summary>
    public static Task ShowFor(Visual owner, AvTestsViewModel av) => new RecordDialog(av).ShowDialog(owner);
}
