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
        // The sign that it is recording: the time so far and the level, until it ends (Stop, Cancel, silence or an error).
        var started = DateTime.UtcNow;
        // Digits of one width, so "Speak now." stands still while the time counts (owner 2026-12-25).
        var clock = new TextBlock { FontWeight = FontWeight.SemiBold, FontFeatures = [FontFeature.Parse("tnum")] };
        void Tick() => clock.Text = string.Format(System.Globalization.CultureInfo.CurrentCulture, Strings.TestsRecordingNow, (DateTime.UtcNow - started).ToString(@"m\:ss", System.Globalization.CultureInfo.InvariantCulture));
        Tick();
        var timer = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        timer.Tick += (_, _) => Tick();
        timer.Start();
        var level = new ProgressBar { Minimum = 0, Maximum = 1, Height = 8 };
        level.Bind(Avalonia.Controls.Primitives.RangeBase.ValueProperty, new Avalonia.Data.Binding(nameof(AvTestsViewModel.MicLevel)) { Source = av });
        // The popup closes by itself when the recording ends, however it ends.
        void Ended(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(AvTestsViewModel.IsRecording) && !av.IsRecording)
            {
                Avalonia.Threading.Dispatcher.UIThread.Post(() => Close());
            }
        }
        av.PropertyChanged += Ended;
        Closed += (_, _) =>
        {
            timer.Stop();
            av.PropertyChanged -= Ended;
        };
        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 8,
            Children =
            {
                clock,
                level,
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
