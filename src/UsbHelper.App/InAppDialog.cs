using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace UsbHelper.App;

/// <summary>Raised before an <see cref="InAppDialog"/> closes; <see cref="Cancel"/> keeps it open.</summary>
public sealed class DialogClosingEventArgs(bool isProgrammatic) : EventArgs
{
    /// <summary>True for <see cref="InAppDialog.Close"/>; false for its close button or Esc.</summary>
    public bool IsProgrammatic { get; } = isProgrammatic;

    public bool Cancel { get; set; }
}

/// <summary>
/// A dialog drawn inside the main window, over a dimmed layer, instead of a window of its own (#634). A second native
/// window made the whole app lag while the aliveness strip redraws at every frame (#616, #632); drawn in the main window it
/// does not. It has the shape of a <see cref="Window"/> (Title, Show, ShowDialog, Close, Closing, Closed), so a window
/// becomes one by changing its base type.
/// </summary>
public class InAppDialog : UserControl
{
    // Room the frame takes around the dialog: the margin and border, and the title bar.
    private const double FrameWidth = 50;
    private const double FrameHeight = 90;

    public static readonly StyledProperty<string?> TitleProperty = AvaloniaProperty.Register<InAppDialog, string?>(nameof(Title));

    private Panel? layer;
    private Control? frame;
    private DockPanel? body;
    private TaskCompletionSource<object?>? done;
    private Size preferred = new(double.NaN, double.NaN);

    /// <summary>Whether the dialog scrolls when the main window is too low for it (#636); off for dialogs that scroll inside.</summary>
    public bool Scrolls { get; set; }

    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public event EventHandler<DialogClosingEventArgs>? Closing;

    public event EventHandler? Closed;

    /// <summary>Raised once the dialog is shown and laid out.</summary>
    public event EventHandler? Opened;

    /// <summary>
    /// Shows the dialog over the main window that holds <paramref name="owner"/> and returns at once. Not modal (#637): no
    /// dimmed layer, so the main window stays usable beside it (the log, a PDF).
    /// </summary>
    public void Show(Visual owner) => Open(owner, modal: false);

    /// <summary>Shows the dialog over a dimmed main window and completes when it closes.</summary>
    public Task ShowDialog(Visual owner) => ShowDialog<object?>(owner);

    /// <summary>Shows the dialog over a dimmed main window and completes with the result given to <see cref="Close"/>.</summary>
    public async Task<T?> ShowDialog<T>(Visual owner)
    {
        Open(owner, modal: true);
        return await done!.Task is T result ? result : default;
    }

    /// <summary>Brings the dialog to the front and focuses it, like a window's Activate.</summary>
    public void Activate()
    {
        if (frame != null && layer != null)
        {
            layer.Children.Remove(frame);
            layer.Children.Add(frame);
            FocusFirst();
        }
    }

    private void Open(Visual owner, bool modal)
    {
        if (frame != null)
        {
            return;
        }
        layer = (TopLevel.GetTopLevel(owner) as MainWindow)?.Dialogs
            ?? throw new InvalidOperationException("An in-app dialog needs the main window");
        done = new TaskCompletionSource<object?>();
        preferred = new Size(Width, Height);
        frame = Frame(modal);
        layer.Children.Add(frame);
        layer.SizeChanged += Fit;
        Fit(null, null);
        FocusFirst();
        Dispatcher.UIThread.Post(() => Opened?.Invoke(this, EventArgs.Empty), DispatcherPriority.Loaded);
    }

    // Like a window: the first control that takes focus has it.
    private void FocusFirst() => Dispatcher.UIThread.Post(() => this.GetVisualDescendants().OfType<InputElement>()
        .FirstOrDefault(element => element.Focusable && element.IsEffectivelyEnabled && element.IsEffectivelyVisible)?.Focus());

    // A dialog with a set width or height (the log, a PDF, the wizard) shrinks to fit inside the main window (#637).
    private void Fit(object? sender, SizeChangedEventArgs? e)
    {
        if (layer == null)
        {
            return;
        }
        if (!double.IsNaN(preferred.Width))
        {
            Width = Math.Max(0, Math.Min(preferred.Width, layer.Bounds.Width - FrameWidth));
        }
        if (!double.IsNaN(preferred.Height))
        {
            Height = Math.Max(0, Math.Min(preferred.Height, layer.Bounds.Height - FrameHeight));
        }
    }

    /// <summary>Closes the dialog with <paramref name="result"/>, unless a <see cref="Closing"/> handler cancels.</summary>
    public void Close(object? result = null) => TryClose(result, isProgrammatic: true);

    private void TryClose(object? result, bool isProgrammatic)
    {
        if (frame == null)
        {
            return;
        }
        var closing = new DialogClosingEventArgs(isProgrammatic);
        Closing?.Invoke(this, closing);
        if (closing.Cancel)
        {
            return;
        }
        if (layer != null)
        {
            layer.SizeChanged -= Fit;
            layer.Children.Remove(frame);
        }
        if (Parent is ScrollViewer scroller)
        {
            scroller.Content = null;
        }
        body?.Children.Remove(this);
        body = null;
        frame = null;
        layer = null;
        Closed?.Invoke(this, EventArgs.Empty);
        done?.TrySetResult(result);
    }

    // The dialog centred on the main window, with its title, a close button and this control; modal, on a dimmed layer
    // that takes every click.
    private Panel Frame(bool modal)
    {
        var title = new TextBlock { FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
        title.Bind(TextBlock.TextProperty, this.GetObservable(TitleProperty));
        var close = new Button
        {
            Content = "✕",
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(10, 4),
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        close.Click += (_, _) => TryClose(null, isProgrammatic: false);
        var bar = new DockPanel { Children = { close, title } };
        DockPanel.SetDock(close, Dock.Right);
        DockPanel.SetDock(bar, Dock.Top);
        var card = new Border
        {
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0x80, 0x80, 0x80)),
            BoxShadow = BoxShadows.Parse("0 4 24 0 #50000000"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(24),
            Child = body = new DockPanel { Children = { bar, Scrolls ? new ScrollViewer { Content = this } : this } },
        };
        card.Bind(Border.BackgroundProperty, card.GetResourceObservable("SystemControlBackgroundAltHighBrush"));
        var panel = new Panel
        {
            Children =
            {
                new Border { Background = modal ? new SolidColorBrush(Color.FromArgb(0x60, 0, 0, 0)) : null },
                card,
            },
        };
        KeyboardNavigation.SetTabNavigation(panel, KeyboardNavigationMode.Cycle);
        panel.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && !e.Handled)
            {
                e.Handled = true;
                TryClose(null, isProgrammatic: false);
            }
        };
        return panel;
    }
}
