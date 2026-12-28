using Avalonia;
using Avalonia.Automation.Peers;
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
    private Size? preferred;
    private IInputElement? focusBefore;

    /// <summary>The class of a modal dialog's frame on the dialog layer.</summary>
    internal const string ModalClass = "modal";

    // Modal dialogs are drawn above every dialog that is not; Activate raises those under them.
    private const int ModalZIndex = 1_000_000;
    private static int raised;

    /// <summary>Whether the dialog scrolls when the main window is too low for it (#636); off for dialogs that scroll inside.</summary>
    public bool Scrolls { get; set; }

    /// <summary>
    /// Whether a click outside the dialog closes it, like its close button: on the dimmed layer of a modal one. Off by
    /// default, so a dialog with work in it (the wizard, settings) is not lost to a stray click.
    /// </summary>
    public bool ClosesOnClickOutside { get; set; }

    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public event EventHandler<DialogClosingEventArgs>? Closing;

    public event EventHandler? Closed;

    /// <summary>Any in-app dialog opened or closed, with its title (#714): the main window logs it and marks the strip.</summary>
    public static event Action<InAppDialog, bool>? AnyOpenedOrClosed;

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
        // Raised by its ZIndex, not moved in the layer: its content stays attached, and modal dialogs stay above it.
        if (frame != null && frame.ZIndex < ModalZIndex)
        {
            frame.ZIndex = ++raised;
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
        CloseOpenPopups(owner);
        done = new TaskCompletionSource<object?>();
        // The size it asks for, once: later Fits change Width and Height.
        preferred ??= new Size(Width, Height);
        focusBefore = TopLevel.GetTopLevel(owner)?.FocusManager?.GetFocusedElement();
        frame = Frame(modal);
        layer.Children.Add(frame);
        AnyOpenedOrClosed?.Invoke(this, true);
        layer.SizeChanged += Fit;
        Fit(null, null);
        FocusFirst();
        Dispatcher.UIThread.Post(() => Opened?.Invoke(this, EventArgs.Empty), DispatcherPriority.Loaded);
    }

    /// <summary>
    /// A popup (a header flyout, a drop-down, a context menu) is drawn above everything in the window, so a dialog opened from
    /// one, or while one is open, would be behind it. Every dialog closes them first and so is always on top (owner 2026-12-22).
    /// </summary>
    internal static void CloseOpenPopups(Visual owner)
    {
        if (TopLevel.GetTopLevel(owner) is not { } top)
        {
            return;
        }
        foreach (var element in top.GetVisualDescendants().ToList())
        {
            switch (element)
            {
                case DesignShell shell:
                    shell.CloseCentred();
                    break;
                case Button { Flyout: { } flyout }:
                    flyout.Hide();
                    break;
                case ComboBox { IsDropDownOpen: true } combo:
                    combo.IsDropDownOpen = false;
                    break;
            }
            if (element is Control { ContextMenu: { IsOpen: true } menu })
            {
                menu.Close();
            }
        }
    }

    // Like a window: the first control that takes focus has it.
    private void FocusFirst() => Dispatcher.UIThread.Post(() => this.GetVisualDescendants().OfType<InputElement>()
        .FirstOrDefault(element => element.Focusable && element.IsEffectivelyEnabled && element.IsEffectivelyVisible)?.Focus());

    // A dialog with a set width or height (the log, a PDF, the wizard) shrinks to fit inside the main window (#637).
    private void Fit(object? sender, SizeChangedEventArgs? e)
    {
        if (layer == null || preferred is not { } size)
        {
            return;
        }
        if (!double.IsNaN(size.Width))
        {
            Width = Math.Max(0, Math.Min(size.Width, layer.Bounds.Width - FrameWidth));
        }
        if (!double.IsNaN(size.Height))
        {
            Height = Math.Max(0, Math.Min(size.Height, layer.Bounds.Height - FrameHeight));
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
        // Only a dialog that has the focus gives it back; one closed while the focus is elsewhere leaves it there.
        var hadFocus = frame.IsKeyboardFocusWithin;
        if (layer != null)
        {
            layer.SizeChanged -= Fit;
            layer.Children.Remove(frame);
        }
        AnyOpenedOrClosed?.Invoke(this, false);
        if (Parent is ScrollViewer scroller)
        {
            scroller.Content = null;
        }
        body?.Children.Remove(this);
        body = null;
        frame = null;
        layer = null;
        // Focus goes back where it was, like an owned window giving it back to its owner.
        if (hadFocus && focusBefore is Visual before && TopLevel.GetTopLevel(before) != null)
        {
            focusBefore.Focus();
        }
        focusBefore = null;
        Closed?.Invoke(this, EventArgs.Empty);
        done?.TrySetResult(result);
    }

    // Enter and Esc click this dialog's own IsDefault and IsCancel buttons. Those buttons listen on the main window, where
    // the dialog opened first would win (#640 review); handled here, the key never gets there.
    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.Handled || (e.Key != Key.Enter && e.Key != Key.Escape))
        {
            return;
        }
        e.Handled = true;
        var button = this.GetVisualDescendants().OfType<Button>()
            .FirstOrDefault(b => b.IsEffectivelyVisible && (e.Key == Key.Enter ? b.IsDefault : b.IsCancel));
        if (button != null)
        {
            if (button.IsEffectivelyEnabled)
            {
                new ButtonAutomationPeer(button).Invoke();
            }
        }
        else if (e.Key == Key.Escape)
        {
            TryClose(null, isProgrammatic: false);
        }
    }

    // The dialog centred on the main window, with its title, a close button and this control; modal, on a dimmed layer
    // that takes every click.
    private Panel Frame(bool modal)
    {
        var title = new TextBlock { Classes = { "dialogtitle" }, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
        title.Bind(TextBlock.TextProperty, this.GetObservable(TitleProperty));
        var close = new Button
        {
            Classes = { "dialogclose", "plain" },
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
        // The look is in styles, not here: Border.dialogcard in Themes/DefaultTheme.axaml for the classic design and in V2Theme.axaml for the new one.
        var card = new Border
        {
            Classes = { "dialogcard" },
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(24),
            Child = body = new DockPanel { Children = { bar, Scrolls ? new ScrollViewer { Content = this } : this } },
        };
        var dim = new Border { Background = modal ? new SolidColorBrush(Color.FromArgb(0x60, 0, 0, 0)) : null };
        if (modal && ClosesOnClickOutside)
        {
            // The card takes its own clicks, so only a click beside it reaches the dimmed layer.
            dim.PointerPressed += (_, e) =>
            {
                e.Handled = true;
                TryClose(null, isProgrammatic: false);
            };
        }
        var panel = new Panel { Children = { dim, card } };
        // The main window is blocked while a dialog with this class is open (MainWindow.BlockUnderModal).
        if (modal)
        {
            panel.Classes.Add(ModalClass);
        }
        // A new dialog opens above those already open; a modal one above every one that is not.
        panel.ZIndex = modal ? ModalZIndex : ++raised;
        KeyboardNavigation.SetTabNavigation(panel, KeyboardNavigationMode.Cycle);
        panel.KeyDown += OnKey;
        return panel;
    }
}
