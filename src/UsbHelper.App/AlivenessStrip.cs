using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;
using Avalonia.Rendering.Composition;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.Diagnostics;
using Label = System.Collections.Generic.IReadOnlyList<(Avalonia.Media.IImmutableGlyphRunReference Run, double Width)>;

namespace UsbHelper.App;

/// <summary>
/// Draws the aliveness line (#470, #473): the last <see cref="AlivenessTrace.Window"/>, newest on the right, over a thin
/// grey centre line with a tick every <see cref="TickEvery"/> that scrolls with it. It draws on the render thread at
/// every frame (#572), so a busy UI thread cannot stall it; the UI thread only sends it a copy of the trace when that
/// changes. It samples on a fixed time grid so peaks do not flicker. Nothing is drawn while the watcher does not answer.
/// It stops redrawing while the window is minimized; the trace keeps recording. A philosophy switch (#618) is a
/// vertical line with the philosophy's name beside it, scrolling with the line.
/// </summary>
public sealed class AlivenessStrip : Control
{
    public static readonly StyledProperty<AlivenessTrace?> TraceProperty =
        AvaloniaProperty.Register<AlivenessStrip, AlivenessTrace?>(nameof(Trace));

    /// <summary>How often the centre line has a tick, so the flow shows while the line is flat.</summary>
    public static readonly TimeSpan TickEvery = TimeSpan.FromSeconds(5);

    // One sample every this many pixels.
    private const double Step = 1.5;

    // Half the height of a tick on the centre line.
    private const double TickHalf = 3;

    private static readonly ImmutablePen CentrePen = new(new ImmutableSolidColorBrush(Color.Parse(StatusColors.Trunk), 0.8), 1);

    private static readonly Dictionary<ConnectionStatus, ImmutablePen> LinePens = Enum.GetValues<ConnectionStatus>()
        .ToDictionary(status => status, status => new ImmutablePen(
            new ImmutableSolidColorBrush(Color.Parse(StatusColors.Hex(status))), 1.5, lineCap: PenLineCap.Round));

    private static readonly ImmutableSolidColorBrush LabelBrush = new(Color.Parse(StatusColors.Trunk));

    private static readonly ImmutablePen SwitchPen = new(LabelBrush, 1);

    // The height of a label at its 10 px font, for placing one low on the strip.
    private const double LabelHeight = 14;

    // The labels (philosophy switches, update steps) as immutable glyph runs with their widths, shaped on the UI thread for the render thread.
    private readonly Dictionary<string, Label> labels = [];

    private CompositionCustomVisual? visual;
    private AlivenessTrace? watched;
    private Window? window;

    public AlivenessTrace? Trace
    {
        get => GetValue(TraceProperty);
        set => SetValue(TraceProperty, value);
    }

    /// <summary>The colour of a level: green above the centre line and on it, orange below green, red below the line.</summary>
    public static ConnectionStatus ColourOf(double level) =>
        level < 0 ? ConnectionStatus.Red : level > 0 && level < 0.5 ? ConnectionStatus.Orange : ConnectionStatus.Green;

    /// <summary>
    /// The strip at <paramref name="now"/> as straight lines: first the centre line, then its ticks, then the line in its
    /// colours (grey is null). The line starts at or before the left edge and ends at the right edge, at now.
    /// <paramref name="switched"/> gets the x of each labelled line (a philosophy switch, an update step) with its text,
    /// and whether its text goes low (<see cref="TraceSwitch.Low"/>).
    /// </summary>
    public static void Draw(AlivenessTrace? trace, DateTimeOffset now, double width, double height,
        Action<Point, Point, ConnectionStatus?> line, Action<double, string, bool>? switched = null)
    {
        if (width <= 0 || height <= 0)
        {
            return;
        }
        var mid = Math.Round(height / 2) + 0.5;
        line(new Point(0, mid), new Point(width, mid), null);
        var span = AlivenessTrace.Window.Ticks;
        var nowTicks = now.UtcTicks;
        for (var at = nowTicks - (nowTicks % TickEvery.Ticks); at >= nowTicks - span; at -= TickEvery.Ticks)
        {
            var x = width - ((double)(nowTicks - at) / span * width);
            line(new Point(x, mid - TickHalf), new Point(x, mid + TickHalf), null);
        }
        if (trace is null)
        {
            return;
        }
        var switches = trace.Switches; // forgets what scrolled out, once per frame
        if (switched != null)
        {
            for (var i = 0; i < switches.Count; i++)
            {
                switched(width - ((double)(nowTicks - switches[i].At.UtcTicks) / span * width), switches[i].Name, switches[i].Low);
            }
        }
        // Room for a mark on the highest level: 0.75 plus three times a bump stays inside.
        var amplitude = height * 0.36;
        var tick = span * Step / width;
        Point? last = null;
        // Each sample sits on a fixed point in time, so between frames the points only slide left; the last one is now.
        for (var k = (long)Math.Floor((nowTicks - span) / tick) - 1; ; k++)
        {
            var atTicks = Math.Min((long)(k * tick), nowTicks);
            var at = new DateTimeOffset(atTicks, TimeSpan.Zero);
            if (trace.ValueAt(at) is { } value && trace.TargetAt(at) is { } target)
            {
                var x = width - ((double)(nowTicks - atTicks) / span * width);
                var point = new Point(x, Math.Clamp(mid - (value * amplitude), 1, height - 1));
                if (last is { } from)
                {
                    line(from, point, ColourOf(target));
                }
                last = point;
            }
            else
            {
                last = null;
            }
            if (atTicks == nowTicks)
            {
                break;
            }
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (ElementComposition.GetElementVisual(this)?.Compositor is { } compositor)
        {
            visual = compositor.CreateCustomVisual(new Painter());
            visual.Size = new Vector(Bounds.Width, Bounds.Height);
            ElementComposition.SetElementChildVisual(this, visual);
        }
        window = TopLevel.GetTopLevel(this) as Window;
        if (window != null)
        {
            window.PropertyChanged += WindowChanged;
        }
        Pause();
        Slow();
        MotionPolicy.LighterChanged += Slow;
        Watch(Trace);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Watch(null);
        MotionPolicy.LighterChanged -= Slow;
        if (window != null)
        {
            window.PropertyChanged -= WindowChanged;
            window = null;
        }
        ElementComposition.SetElementChildVisual(this, null);
        visual = null;
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (visual != null)
        {
            visual.Size = new Vector(e.NewSize.Width, e.NewSize.Height);
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TraceProperty && visual != null)
        {
            Watch(Trace);
        }
    }

    // Follows one trace's changes, and sends the render thread a copy now and at each change.
    private void Watch(AlivenessTrace? trace)
    {
        if (watched != null)
        {
            watched.Changed -= Send;
        }
        watched = trace;
        if (watched != null)
        {
            watched.Changed += Send;
        }
        Send();
    }

    private void Send()
    {
        if (visual == null)
        {
            return;
        }
        var shown = (watched?.Switches ?? []).Select(change => change.Name).ToHashSet();
        foreach (var gone in labels.Keys.Where(name => !shown.Contains(name)).ToList())
        {
            labels.Remove(gone); // labels are free text now (#714): keep only those still on the strip
        }
        foreach (var change in watched?.Switches ?? [])
        {
            if (!labels.ContainsKey(change.Name))
            {
                var layout = new TextLayout(change.Name, Typeface.Default, 10, LabelBrush);
                labels[change.Name] = [.. layout.TextLines.SelectMany(text => text.TextRuns).OfType<ShapedTextRun>()
                    .Select(run => (Reference: run.GlyphRun.TryCreateImmutableGlyphRunReference(), run.GlyphRun.Bounds.Width))
                    .Where(run => run.Reference != null).Select(run => (run.Reference!, run.Width))];
            }
        }
        visual.SendHandlerMessage(new Show(watched?.Copy(), new Dictionary<string, Label>(labels)));
    }

    private void WindowChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Window.WindowStateProperty)
        {
            Pause();
        }
    }

    // The lighter mode (a slow machine): the strip redraws at 10 frames a second instead of every frame.
    private void Slow() => visual?.SendHandlerMessage(new Throttle(MotionPolicy.Lighter));

    private void Pause() => visual?.SendHandlerMessage(new Paused(window?.WindowState == WindowState.Minimized));

    private sealed record Show(AlivenessTrace? Trace, IReadOnlyDictionary<string, Label> Labels);

    private sealed record Paused(bool Minimized);

    private sealed record Throttle(bool On);

    // Runs on the render thread: redraws at every frame from its own copy of the trace.
    private sealed class Painter : CompositionCustomVisualHandler
    {
        private readonly Action<Point, Point, ConnectionStatus?> line;
        private readonly Action<double, string, bool> switched;
        private AlivenessTrace? trace;
        private IReadOnlyDictionary<string, Label> labels = new Dictionary<string, Label>();
        private ImmediateDrawingContext? context;
        private bool paused;
        private bool throttled;
        private long drawn;

        public Painter()
        {
            line = (from, to, colour) => context!.DrawLine(colour is { } c ? LinePens[c] : CentrePen, from, to);
            switched = (x, name, low) =>
            {
                var drawing = context!;
                drawing.DrawLine(SwitchPen, new Point(x, 0), new Point(x, EffectiveSize.Y));
                if (labels.GetValueOrDefault(name) is not { } runs)
                {
                    return;
                }
                var total = 0.0;
                for (var i = 0; i < runs.Count; i++)
                {
                    total += runs[i].Width;
                }
                // Right of the line once it fits, so the name shows at once at the right edge.
                var left = x + 3 + total <= EffectiveSize.X ? x + 3 : x - 3 - total;
                for (var i = 0; i < runs.Count; i++)
                {
                    using (drawing.PushPreTransform(Matrix.CreateTranslation(left, low ? EffectiveSize.Y - LabelHeight : 1)))
                    {
                        drawing.DrawGlyphRun(LabelBrush, runs[i].Run);
                    }
                    left += runs[i].Width;
                }
            };
        }

        public override void OnMessage(object message)
        {
            if (message is Show show)
            {
                trace = show.Trace;
                labels = show.Labels;
            }
            else if (message is Paused pause)
            {
                paused = pause.Minimized;
            }
            else if (message is Throttle throttle)
            {
                throttled = throttle.On;
            }
            Next();
        }

        public override void OnAnimationFrameUpdate()
        {
            var now = Environment.TickCount64;
            if (!throttled || now - drawn >= 100)
            {
                drawn = now;
                Invalidate();
            }
            Next();
        }

        // The next frame, unless the window is minimized: a later message starts the frames again.
        private void Next()
        {
            if (!paused)
            {
                RegisterForNextAnimationFrameUpdate();
            }
        }

        public override void OnRender(ImmediateDrawingContext drawing)
        {
            var size = EffectiveSize;
            using (drawing.PushClip(new Rect(0, 0, size.X, size.Y)))
            {
                context = drawing;
                Draw(trace, DateTimeOffset.UtcNow, size.X, size.Y, line, switched);
                context = null;
            }
        }
    }
}
