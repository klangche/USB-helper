using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Rendering;

namespace UsbHelper.App;

/// <summary>
/// The hidden frame-time overlay (Ctrl+Shift+F, Cmd+Shift+F on macOS): frames per second and the longest gap between two
/// frames as the UI thread sees them, which is what the animations get, plus Avalonia's own layout and render time graphs.
/// It asks for every frame only while shown.
/// </summary>
internal sealed class FrameMeter(Window window, Panel host)
{
    private static readonly TimeSpan Kept = TimeSpan.FromSeconds(3);

    private readonly Queue<(TimeSpan At, double Gap)> gaps = new();
    private readonly TextBlock text = new() { Foreground = Brushes.White, FontSize = 14 };
    private Border? box;
    private TimeSpan? last;
    private TimeSpan written;
    private int run;

    internal bool Shown => box != null;

    internal string Text => text.Text ?? "";

    internal void Toggle()
    {
        run++; // A frame asked for before this toggle is ignored.
        if (box != null)
        {
            host.Children.Remove(box);
            box = null;
            window.RendererDiagnostics.DebugOverlays = RendererDebugOverlays.None;
            return;
        }
        gaps.Clear();
        last = null;
        text.Text = "Measuring";
        box = new Border
        {
            Child = text,
            Background = new SolidColorBrush(Color.Parse("#CC000000")),
            Padding = new Thickness(8, 4),
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top,
            IsHitTestVisible = false,
        };
        host.Children.Add(box);
        window.RendererDiagnostics.DebugOverlays = RendererDebugOverlays.LayoutTimeGraph | RendererDebugOverlays.RenderTimeGraph;
        Ask(run);
    }

    private void Ask(int asked) => window.RequestAnimationFrame(at =>
    {
        if (asked != run)
        {
            return;
        }
        Frame(at);
        Ask(asked);
    });

    /// <summary>One frame at <paramref name="at"/>: the text shows the last three seconds, four times a second.</summary>
    internal void Frame(TimeSpan at)
    {
        if (last is { } before)
        {
            gaps.Enqueue((at, (at - before).TotalMilliseconds));
        }
        last = at;
        while (gaps.Count > 0 && at - gaps.Peek().At > Kept)
        {
            gaps.Dequeue();
        }
        if (gaps.Count > 0 && at - written >= TimeSpan.FromMilliseconds(250))
        {
            written = at;
            text.Text = string.Create(CultureInfo.InvariantCulture,
                $"{1000 / gaps.Average(each => each.Gap):0} fps   worst frame {gaps.Max(each => each.Gap):0} ms (last 3 s)");
        }
    }
}
