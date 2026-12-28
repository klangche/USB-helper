using System.Collections.ObjectModel;
using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace UsbHelper.App;

/// <summary>
/// A log shown as one read-only text, so the mouse and Select all (Ctrl+A, Cmd+A) select across lines and Copy takes it all.
/// A text block per line selects one line at a time. The view stays at the newest line after each change.
/// </summary>
public sealed class ContinuousLog : TextBox
{
    public static readonly StyledProperty<ObservableCollection<string>?> LinesProperty =
        AvaloniaProperty.Register<ContinuousLog, ObservableCollection<string>?>(nameof(Lines));

    private ObservableCollection<string>? watched;

    public ContinuousLog()
    {
        IsReadOnly = true;
        AcceptsReturn = true;
        TextWrapping = TextWrapping.Wrap;
        FontFamily = new FontFamily("monospace");
        BorderThickness = new Thickness(0);
        Background = Brushes.Transparent;
        // Following the newest line scrolls the log itself, never the page around it.
        AddHandler(RequestBringIntoViewEvent, (_, e) => e.Handled = true);
    }

    public ObservableCollection<string>? Lines
    {
        get => GetValue(LinesProperty);
        set => SetValue(LinesProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(TextBox);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == LinesProperty)
        {
            if (watched != null)
            {
                watched.CollectionChanged -= Changed;
            }
            watched = Lines;
            if (watched != null)
            {
                watched.CollectionChanged += Changed;
            }
            Refill();
        }
    }

    private void Changed(object? sender, NotifyCollectionChangedEventArgs e) => Refill();

    private void Refill()
    {
        Text = watched == null ? "" : string.Join('\n', watched);
        ScrollToEnd();
    }

    /// <summary>Shows the newest line.</summary>
    public void ScrollToEnd() => CaretIndex = Text?.Length ?? 0;
}
