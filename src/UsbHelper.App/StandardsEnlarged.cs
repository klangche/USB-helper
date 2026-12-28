using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Avalonia.Threading;

namespace UsbHelper.App;

/// <summary>
/// One card of the USB standards page, large over the whole window (owner 2026-12-27): it grows out of its place and goes
/// back into it, with the page blurred behind. It is scaled to fit, so nothing ever scrolls. A click or Esc closes it. It
/// lies on the dialog layer as a modal dialog does, so the window under it takes no input.
/// </summary>
internal sealed class StandardsEnlarged : Panel
{
    // A narrow card is laid out this wide, so its text does not become huge lines of two words.
    private const double LeastWidth = 640;

    // Above dialogs that are not modal, under every modal one, so a question the app asks is never hidden behind a card.
    private const int UnderDialogs = 999_999;

    private static readonly TimeSpan Time = TimeSpan.FromMilliseconds(220);

    private readonly Panel layer;
    private readonly Control source;
    private readonly Border card;
    private readonly Viewbox box;
    private IInputElement? focusBefore;
    private bool closing;

    private StandardsEnlarged(Panel layer, Control source, Border card)
    {
        (this.layer, this.source, this.card) = (layer, source, card);
        card.Width = Math.Max(LeastWidth, source.Bounds.Width);
        card.Margin = default;
        card.IsHitTestVisible = false; // every click is this panel's, and closes it
        box = new Viewbox { Child = card, Margin = new Thickness(24), RenderTransformOrigin = new RelativePoint(0, 0, RelativeUnit.Absolute) };
        Styles.Add(new StyleInclude(new Uri("avares://UsbHelper/")) { Source = new Uri("avares://UsbHelper/StandardsStyles.axaml") });
        Classes.Add(InAppDialog.ModalClass);
        Background = new SolidColorBrush(Color.FromArgb(0x60, 0, 0, 0));
        Focusable = true;
        ZIndex = UnderDialogs;
        Children.Add(box);
        Tapped += (_, _) => Close();
        KeyDown += (_, e) =>
        {
            if (e.Key is Key.Escape or Key.Enter)
            {
                e.Handled = true;
                Close();
            }
            else if (e.Key == Key.Tab)
            {
                e.Handled = true;
            }
        };
    }

    /// <summary>Opens <paramref name="card"/>, a second copy of <paramref name="source"/>. Nothing outside the main window.</summary>
    public static void Open(Control source, Border card)
    {
        if (TopLevel.GetTopLevel(source) is not MainWindow window || window.Dialogs.Children.OfType<StandardsEnlarged>().Any())
        {
            return;
        }
        InAppDialog.CloseOpenPopups(source);
        var open = new StandardsEnlarged(window.Dialogs, source, card) { focusBefore = window.FocusManager?.GetFocusedElement() };
        if (!MotionPolicy.Reduced)
        {
            open.Opacity = 0; // until it is laid out and placed over its card
        }
        window.Dialogs.Children.Add(open);
        Dispatcher.UIThread.Post(open.Grow, DispatcherPriority.Loaded);
    }

    // The transform that lays the large card over the small one.
    internal ITransform AtSource()
    {
        var from = source.TranslatePoint(default, this) ?? default;
        var at = card.TranslatePoint(default, box) ?? default; // inside the scaled box
        var origin = box.Bounds.Position;
        var width = (card.TranslatePoint(new Point(card.Bounds.Width, 0), box) ?? default).X - at.X;
        var scale = width > 0 ? source.Bounds.Width / width : 1;
        var builder = TransformOperations.CreateBuilder(2);
        // Scale first: Avalonia applies these in the order given, so a move before the scale would be shrunk with it and the
        // picture would start towards the top left of its card.
        builder.AppendScale(scale, scale);
        builder.AppendTranslate(from.X - origin.X - (at.X * scale), from.Y - origin.Y - (at.Y * scale));
        return builder.Build();
    }

    private void Grow()
    {
        Focus();
        if (MotionPolicy.Reduced || closing)
        {
            return;
        }
        box.RenderTransform = AtSource();
        Opacity = 1;
        Dispatcher.UIThread.Post(
            () =>
            {
                box.Transitions = [Move()];
                box.RenderTransform = TransformOperations.Parse("scale(1) translate(0px, 0px)");
            },
            DispatcherPriority.Background);
    }

    private static TransformOperationsTransition Move() =>
        new() { Property = RenderTransformProperty, Duration = Time * MotionPolicy.Slowdown, Easing = new CubicEaseOut() };

    private void Close()
    {
        if (closing)
        {
            return;
        }
        closing = true;
        // With no motion, or when a newer page has replaced the card it came from, it just goes.
        if (MotionPolicy.Reduced || TopLevel.GetTopLevel(source) == null)
        {
            Remove();
            return;
        }
        // Back to where it came from; the transform is read with the box at rest.
        box.Transitions = null;
        box.RenderTransform = null;
        var back = AtSource();
        box.RenderTransform = TransformOperations.Parse("scale(1) translate(0px, 0px)");
        box.Transitions = [Move()];
        box.RenderTransform = back;
        DispatcherTimer.RunOnce(Remove, Time * MotionPolicy.Slowdown);
    }

    private void Remove()
    {
        var hadFocus = IsKeyboardFocusWithin;
        layer.Children.Remove(this);
        if (hadFocus && focusBefore is Visual before && TopLevel.GetTopLevel(before) != null)
        {
            focusBefore.Focus();
        }
    }
}
