using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.Throughput;

namespace UsbHelper.App;

/// <summary>Which line of the throughput chart a segment belongs to.</summary>
public enum ChartLine
{
    Read,
    Written,
    Link,
}

/// <summary>
/// A small live chart of one device's or hub's throughput (#587): the last <see cref="ThroughputHistory.Window"/>,
/// newest on the right, read and write, and the link's signalling rate as a dashed line. It draws only when its rates
/// change (about once a second while a test runs), so it costs nothing while idle. The same on Windows and macOS.
/// </summary>
public sealed class ThroughputChart : Control
{
    public static readonly StyledProperty<IReadOnlyList<ThroughputRate>?> RatesProperty =
        AvaloniaProperty.Register<ThroughputChart, IReadOnlyList<ThroughputRate>?>(nameof(Rates));

    public static readonly StyledProperty<double?> LinkProperty =
        AvaloniaProperty.Register<ThroughputChart, double?>(nameof(Link));

    /// <summary>The colours of the read and write lines, also named in the chart's hover.</summary>
    public const string ReadColour = "#1E88E5";

    public const string WrittenColour = "#FB8C00";

    private static readonly ImmutablePen ReadPen = new(new ImmutableSolidColorBrush(Color.Parse(ReadColour)), 1.5, lineCap: PenLineCap.Round);
    private static readonly ImmutablePen WrittenPen = new(new ImmutableSolidColorBrush(Color.Parse(WrittenColour)), 1.5, lineCap: PenLineCap.Round);
    private static readonly ImmutablePen LinkPen = new(new ImmutableSolidColorBrush(Color.Parse(StatusColors.Trunk)), 1,
        new ImmutableDashStyle([3, 3], 0));
    private static readonly ImmutablePen FramePen = new(new ImmutableSolidColorBrush(Color.Parse(StatusColors.Trunk), 0.5), 1);

    static ThroughputChart() => AffectsRender<ThroughputChart>(RatesProperty, LinkProperty);

    public IReadOnlyList<ThroughputRate>? Rates
    {
        get => GetValue(RatesProperty);
        set => SetValue(RatesProperty, value);
    }

    public double? Link
    {
        get => GetValue(LinkProperty);
        set => SetValue(LinkProperty, value);
    }

    /// <summary>
    /// The chart as straight lines. The newest rate sits at the right edge; each second is one step of
    /// width / <see cref="ThroughputHistory.Window"/>. The top is the link's rate, or the highest rate when that is higher
    /// or the link is unknown (a "10 Gbps or more" link can carry more), so a link line always fits.
    /// </summary>
    public static void Draw(IReadOnlyList<ThroughputRate>? rates, double? link, double width, double height, Action<Point, Point, ChartLine> line)
    {
        if (width <= 0 || height <= 0 || rates is not { Count: > 0 })
        {
            return;
        }
        var peak = rates.Max(rate => Math.Max(rate.ReadPerSecond, rate.WrittenPerSecond));
        var top = Math.Max(Math.Max(link ?? 0, peak), 1);
        var bottom = height - 1;
        double Y(double value) => bottom - (value / top * (height - 2));
        if (link is { } known)
        {
            line(new Point(0, Y(known)), new Point(width, Y(known)), ChartLine.Link);
        }
        var newest = rates[^1].Second;
        var step = width / ThroughputHistory.Window.TotalSeconds;
        for (var i = 1; i < rates.Count; i++)
        {
            // A missing second (a gap) breaks the line rather than drawing across it.
            if (rates[i].Second != rates[i - 1].Second + 1)
            {
                continue;
            }
            var x0 = width - ((newest - rates[i - 1].Second) * step);
            var x1 = width - ((newest - rates[i].Second) * step);
            line(new Point(x0, Y(rates[i - 1].ReadPerSecond)), new Point(x1, Y(rates[i].ReadPerSecond)), ChartLine.Read);
            line(new Point(x0, Y(rates[i - 1].WrittenPerSecond)), new Point(x1, Y(rates[i].WrittenPerSecond)), ChartLine.Written);
        }
    }

    public override void Render(DrawingContext context)
    {
        var size = Bounds.Size;
        context.DrawRectangle(null, FramePen, new Rect(0.5, 0.5, Math.Max(0, size.Width - 1), Math.Max(0, size.Height - 1)));
        using (context.PushClip(new Rect(size)))
        {
            Draw(Rates, Link, size.Width, size.Height, (from, to, kind) => context.DrawLine(kind switch
            {
                ChartLine.Read => ReadPen,
                ChartLine.Written => WrittenPen,
                _ => LinkPen,
            }, from, to));
        }
    }
}
