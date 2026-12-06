using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.Diagnostics;

namespace UsbHelper.App;

/// <summary>
/// Draws the aliveness line (#470, #473): the last <see cref="AlivenessTrace.Window"/>, newest on the right, over a thin
/// grey centre line. It redraws in step with the screen and scrolls by the clock, sampling on a fixed time grid so peaks
/// do not flicker. Nothing is drawn while the watcher does not answer. It stops redrawing while the window is minimized.
/// </summary>
public sealed class AlivenessStrip : Control
{
    public static readonly StyledProperty<AlivenessTrace?> TraceProperty =
        AvaloniaProperty.Register<AlivenessStrip, AlivenessTrace?>(nameof(Trace));

    // One sample every this many pixels.
    private const double Step = 1.5;

    private static readonly IPen CentrePen = new Pen(new SolidColorBrush(Color.Parse(StatusColors.Trunk), 0.8), 1);

    private static readonly Dictionary<ConnectionStatus, IPen> LinePens = Enum.GetValues<ConnectionStatus>()
        .ToDictionary(status => status, status => (IPen)new Pen(new SolidColorBrush(Color.Parse(StatusColors.Hex(status))), 1.5,
            lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round));

    private readonly TimeProvider clock = TimeProvider.System;
    private Window? window;
    private bool attached;
    private bool frameRequested;

    public AlivenessTrace? Trace
    {
        get => GetValue(TraceProperty);
        set => SetValue(TraceProperty, value);
    }

    /// <summary>The colour of a level: green above the centre line and on it, orange below green, red below the line.</summary>
    public static ConnectionStatus ColourOf(double level) =>
        level < 0 ? ConnectionStatus.Red : level > 0 && level < 0.5 ? ConnectionStatus.Orange : ConnectionStatus.Green;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        attached = true;
        window = TopLevel.GetTopLevel(this) as Window;
        if (window != null)
        {
            window.PropertyChanged += WindowChanged;
        }
        RequestFrame();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        attached = false;
        if (window != null)
        {
            window.PropertyChanged -= WindowChanged;
            window = null;
        }
        base.OnDetachedFromVisualTree(e);
    }

    private void WindowChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Window.WindowStateProperty)
        {
            RequestFrame();
        }
    }

    private void RequestFrame()
    {
        if (!frameRequested && attached && window?.WindowState != WindowState.Minimized)
        {
            frameRequested = true;
            TopLevel.GetTopLevel(this)?.RequestAnimationFrame(_ =>
            {
                frameRequested = false;
                InvalidateVisual();
                RequestFrame();
            });
        }
    }

    public override void Render(DrawingContext context)
    {
        var width = Bounds.Width;
        var height = Bounds.Height;
        if (width <= 0 || height <= 0)
        {
            return;
        }
        var mid = Math.Round(height / 2) + 0.5;
        context.DrawLine(CentrePen, new Point(0, mid), new Point(width, mid));
        if (Trace is not { } trace)
        {
            return;
        }
        _ = trace.Marks; // forgets what scrolled out, once per frame
        // Room for a mark on the highest level: 0.75 plus three times a bump stays inside.
        var amplitude = height * 0.36;
        var now = clock.GetUtcNow().UtcTicks;
        var span = AlivenessTrace.Window.Ticks;
        var tick = span * Step / width;
        ConnectionStatus? colour = null;
        StreamGeometry? run = null;
        StreamGeometryContext? path = null;
        Point last = default;

        void Flush()
        {
            if (path != null)
            {
                path.Dispose();
                context.DrawGeometry(null, LinePens[colour!.Value], run!);
            }
            path = null;
            run = null;
        }

        // Each sample sits on a fixed point in time, so between frames the points only slide left.
        for (var k = (long)Math.Floor((now - span) / tick) - 1; k * tick <= now; k++)
        {
            var at = new DateTimeOffset((long)(k * tick), TimeSpan.Zero);
            var x = width - ((now - (k * tick)) / span * width);
            if (trace.ValueAt(at) is not { } value || trace.TargetAt(at) is not { } target)
            {
                Flush();
                continue;
            }
            var point = new Point(x, Math.Clamp(mid - (value * amplitude), 1, height - 1));
            var status = ColourOf(target);
            if (path == null || status != colour)
            {
                var from = path == null ? point : last;
                Flush();
                colour = status;
                run = new StreamGeometry();
                path = run.Open();
                path.BeginFigure(from, false);
            }
            path.LineTo(point);
            last = point;
        }
        Flush();
    }
}
