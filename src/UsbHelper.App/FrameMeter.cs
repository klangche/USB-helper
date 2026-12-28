using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Threading;
using UsbHelper.App.Resources;

namespace UsbHelper.App;

/// <summary>
/// The hidden frame-time overlay (Ctrl+Shift+F, Cmd+Shift+F on macOS): frames per second and the longest gap between two
/// frames as the UI thread sees them, which is what the animations get, and a graph of the worst gap in each kept second.
/// Avalonia's own time graphs are not used: they forget everything when hidden.
/// Measuring runs while it is shown and for 15 minutes after it is hidden; showing it again in that time goes on with the
/// same run. Saving the data stops it too. A stopped run can be saved for 5 more minutes and is then deleted. The last hour
/// is kept, one row a second, with a summary of the whole run. A failure turns the overlay off and stops measuring instead
/// of closing the app (#1209).
/// </summary>
internal sealed class FrameMeter(Window window, Panel host, Action<Exception> failed)
{
    private const int KeptSeconds = 3600;
    private const int GraphedSeconds = 300;
    private static readonly TimeSpan AfterHidden = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan AfterStopped = TimeSpan.FromMinutes(5);

    private readonly Queue<(TimeOnly Time, double Fps, double Worst, string State)> rows = new();
    private readonly List<double> second = [];
    private TimeSpan? secondStart;
    private string state = "active";
    private bool measuring;
    private TimeOnly? started;
    private TimeSpan ran;

    // Over the whole run, of the seconds with the window in front: the others only show that it was not drawn.
    private int activeFrames;
    private double activeSeconds;
    private double lowest = double.MaxValue;
    private double worst;

    private static readonly TimeSpan Kept = TimeSpan.FromSeconds(3);

    private readonly Queue<(TimeSpan At, double Gap)> gaps = new();
    private readonly TextBlock text = new() { Foreground = Brushes.White, FontSize = 14 };
    private FrameGraph? graph;
    private Border? box;
    private bool minimized; // since the last frame
    private DispatcherTimer? countdown;
    private long lastFrame; // a timestamp, for the time no frame tells of
    private TimeSpan? last;
    private TimeSpan written;
    private int run;

    internal bool Shown => box != null;

    internal string Text => text.Text ?? "";

    /// <summary>What the graph draws, oldest first: the worst gap of each kept second, in ms.</summary>
    internal IEnumerable<double> Graphed => rows.TakeLast(GraphedSeconds).Select(row => row.Worst);

    internal bool Measuring => measuring;

    /// <summary>How long until the hidden run stops, or the stopped one is deleted; null when neither is counting down.</summary>
    internal TimeSpan? Countdown => countdown is { IsEnabled: true } timer ? timer.Interval : null;

    /// <summary>Called when a second is added and when the run stops or is deleted, so an open page follows.</summary>
    internal Action? Changed { get; set; }

    /// <summary>Whether there is anything to save.</summary>
    internal bool HasData => rows.Count > 0;

    internal void Toggle()
    {
        try
        {
            Switch();
        }
        catch (Exception e)
        {
            Fail(e);
        }
    }

    /// <summary>Turns the overlay off after a failure and reports it.</summary>
    internal void Fail(Exception e)
    {
        Stop();
        failed(e);
    }

    /// <summary>Takes the overlay off and ends the run; what it measured can be saved for a while yet.</summary>
    private void Stop()
    {
        // Minimized, no frame has come to count the time since the last one: it still ran.
        if (measuring && last != null && window.WindowState == WindowState.Minimized)
        {
            ran += System.Diagnostics.Stopwatch.GetElapsedTime(lastFrame);
        }
        run++;
        measuring = false;
        Dispatcher.UIThread.UnhandledException -= Unhandled;
        window.PropertyChanged -= Minimized;
        Remove();
        if (last is { } at)
        {
            Close(at);
        }
        CountDown(AfterStopped);
        Changed?.Invoke();
    }

    /// <summary>The data was saved: that ends a run that is still going.</summary>
    internal void Saved()
    {
        if (measuring)
        {
            Stop();
        }
    }

    /// <summary>The countdown ran out: a hidden run stops, a stopped one is deleted.</summary>
    internal void Expire()
    {
        countdown?.Stop();
        if (measuring)
        {
            Stop();
        }
        else
        {
            Delete();
            Changed?.Invoke();
        }
    }

    private void CountDown(TimeSpan length)
    {
        if (countdown == null)
        {
            countdown = new DispatcherTimer();
            countdown.Tick += (_, _) => Expire();
        }
        countdown.Stop();
        countdown.Interval = length;
        countdown.Start();
    }

    private void Delete()
    {
        rows.Clear();
        second.Clear();
        secondStart = null;
        gaps.Clear();
        last = null;
        started = null;
        ran = TimeSpan.Zero;
        activeFrames = 0;
        activeSeconds = 0;
        lowest = double.MaxValue;
        worst = 0;
        minimized = false;
        text.Text = "Measuring";
    }

    // No frame comes while minimized, so the gap is only known afterwards: remembered, so it is not drawn as a hang.
    private void Minimized(object? sender, AvaloniaPropertyChangedEventArgs e) =>
        minimized |= e.Property == Window.WindowStateProperty
            && (window.WindowState == WindowState.Minimized || Equals(e.OldValue, WindowState.Minimized));

    // The text and graph are used again by the next box, and a control can only have one parent: the old box lets go of them.
    private void Remove()
    {
        if (box != null)
        {
            host.Children.Remove(box);
            ((StackPanel)box.Child!).Children.Clear();
            box = null;
        }
    }

    // An exception on the UI thread while measuring is taken as the overlay's: it goes off and the app stays.
    private void Unhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        Fail(e.Exception);
    }

    private void Switch()
    {
        if (box != null)
        {
            Dispatcher.UIThread.UnhandledException -= Unhandled;
            Remove();
            CountDown(AfterHidden);
            return;
        }
        Dispatcher.UIThread.UnhandledException += Unhandled;
        countdown?.Stop();
        if (!measuring)
        {
            Delete(); // A stopped run is not carried on: this is a new one.
            Changed?.Invoke();
        }
        graph ??= new FrameGraph(rows) { Width = GraphedSeconds, Height = 48 };
        box = new Border
        {
            Child = new StackPanel
            {
                Spacing = 4,
                Children =
                {
                    text,
                    graph,
                    new TextBlock { Text = Strings.FrameGraphCaption, Foreground = Brushes.White, FontSize = 11, Opacity = 0.7 },
                },
            },
            Background = new SolidColorBrush(Color.Parse("#CC000000")),
            Padding = new Thickness(8, 4),
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top,
            IsHitTestVisible = false,
        };
        host.Children.Add(box);
        graph.InvalidateVisual();
        if (!measuring)
        {
            measuring = true;
            window.PropertyChanged += Minimized;
            started = TimeOnly.FromDateTime(DateTime.Now);
            Ask(++run); // A frame asked for before a failure is ignored.
        }
    }

    private void Ask(int asked) => window.RequestAnimationFrame(at =>
    {
        if (asked != run)
        {
            return;
        }
        try
        {
            Frame(at);
            Ask(asked);
        }
        catch (Exception e)
        {
            Fail(e);
        }
    });

    /// <summary>One frame at <paramref name="at"/>: the text shows the last three seconds, four times a second.</summary>
    internal void Frame(TimeSpan at)
    {
        if (last is { } before)
        {
            var gap = (at - before).TotalMilliseconds;
            ran += at - before;
            gaps.Enqueue((at, gap));
            Record(at, gap);
        }
        last = at;
        lastFrame = System.Diagnostics.Stopwatch.GetTimestamp();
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

    // One row a second. A second with any frame minimized or in the background is marked so; a pause of a second or
    // more gets a row of its own, so it never hides inside an ordinary one.
    private void Record(TimeSpan at, double gap)
    {
        if (gap >= 1000)
        {
            Close(at - TimeSpan.FromMilliseconds(gap));
        }
        var now = minimized || window.WindowState == WindowState.Minimized ? "minimized" : window.IsActive ? "active" : "background";
        minimized = false;
        if (second.Count == 0 || now != "active")
        {
            state = gap >= 1000 && now == "active" ? "pause" : now;
        }
        second.Add(gap);
        secondStart ??= at - TimeSpan.FromMilliseconds(gap);
        if (at - secondStart.Value >= TimeSpan.FromSeconds(1))
        {
            Close(at);
        }
    }

    private void Close(TimeSpan at)
    {
        if (second.Count == 0 || secondStart is not { } start || at <= start)
        {
            return;
        }
        var fps = second.Count / (at - start).TotalSeconds;
        if (state == "active")
        {
            activeFrames += second.Count;
            activeSeconds += (at - start).TotalSeconds;
            lowest = Math.Min(lowest, fps);
            worst = Math.Max(worst, second.Max());
        }
        rows.Enqueue((TimeOnly.FromDateTime(DateTime.Now), fps, second.Max(), state));
        while (rows.Count > KeptSeconds)
        {
            rows.Dequeue();
        }
        second.Clear();
        secondStart = null;
        graph?.InvalidateVisual();
        Changed?.Invoke();
    }

    /// <summary>When measuring started, how long it has run and, over the whole run, the frame rate. Empty before any data.</summary>
    internal string Summary()
    {
        if (!HasData || started is not { } from)
        {
            return "";
        }
        var length = ran.TotalHours >= 1 ? $"{(int)ran.TotalHours} h {ran.Minutes} min"
            : ran.TotalMinutes >= 1 ? $"{ran.Minutes} min {ran.Seconds} s"
            : $"{ran.Seconds} s";
        var line = string.Format(CultureInfo.InvariantCulture, measuring ? Strings.FrameRunSummary : Strings.FrameRunStopped,
            from.ToString("HH:mm:ss", CultureInfo.InvariantCulture), length);
        return activeSeconds > 0
            ? line + "\n" + string.Format(CultureInfo.InvariantCulture, Strings.FrameRateSummary,
                Math.Round(activeFrames / activeSeconds), Math.Round(lowest), Math.Round(worst))
            : line;
    }

    /// <summary>One bar a second, newest at the right: its height is the worst gap, full from 100 ms. Orange is a dropped
    /// frame, red a stall of a quarter second or more, grey a second it was minimized.</summary>
    private sealed class FrameGraph(Queue<(TimeOnly Time, double Fps, double Worst, string State)> rows) : Control
    {
        public override void Render(DrawingContext context)
        {
            context.FillRectangle(new SolidColorBrush(Color.Parse("#33FFFFFF")), new Rect(0, Bounds.Height - 1, Bounds.Width, 1));
            var x = Bounds.Width - Math.Min(rows.Count, GraphedSeconds);
            foreach (var row in rows.TakeLast(GraphedSeconds))
            {
                var height = Math.Max(1, Math.Min(row.Worst, 100) / 100 * Bounds.Height);
                var brush = row.State == "minimized" ? Brushes.Gray
                    : row.Worst >= 250 ? Brushes.Red
                    : row.Worst > 34 ? Brushes.Orange
                    : Brushes.LightGreen;
                context.FillRectangle(brush, new Rect(x++, Bounds.Height - height, 1, height));
            }
        }
    }

    /// <summary>The kept rows as CSV. It names the app's version and the operating system, nothing about the person or computer.</summary>
    internal string Csv() => string.Create(CultureInfo.InvariantCulture,
        $"# USB-helper {ViewModels.AppVersion.Current}, {System.Runtime.InteropServices.RuntimeInformation.OSDescription}, scaling {window.RenderScaling}\n")
        + (HasData ? $"# {Summary().Replace("\n", ". ", StringComparison.Ordinal)}\n" : "")
        + "time,fps,worst_frame_ms,window\n"
        + string.Concat(rows.Select(row => string.Create(CultureInfo.InvariantCulture, $"{row.Time:HH\\:mm\\:ss},{row.Fps:0},{row.Worst:0},{row.State}\n")));
}
