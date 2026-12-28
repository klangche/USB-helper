using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace UsbHelper.App;

/// <summary>A level meter bar: the level, and a thin marker where the recent peak was, which falls slowly (#918).</summary>
public sealed class LevelBar : Control
{
    public static readonly StyledProperty<double> ValueProperty = AvaloniaProperty.Register<LevelBar, double>(nameof(Value));
    public static readonly StyledProperty<double> PeakProperty = AvaloniaProperty.Register<LevelBar, double>(nameof(Peak));
    public static readonly StyledProperty<IBrush?> FillProperty = AvaloniaProperty.Register<LevelBar, IBrush?>(nameof(Fill), Brushes.SteelBlue);
    public static readonly StyledProperty<IBrush?> TrackProperty = AvaloniaProperty.Register<LevelBar, IBrush?>(nameof(Track), new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.FromArgb(64, 128, 128, 128)));
    public static readonly StyledProperty<IBrush?> MarkerProperty = AvaloniaProperty.Register<LevelBar, IBrush?>(nameof(Marker), Brushes.Gray);

    static LevelBar() => AffectsRender<LevelBar>(ValueProperty, PeakProperty, FillProperty, TrackProperty, MarkerProperty);

    /// <summary>The level, 0 to 1.</summary>
    public double Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    /// <summary>The recent peak, 0 to 1.</summary>
    public double Peak
    {
        get => GetValue(PeakProperty);
        set => SetValue(PeakProperty, value);
    }

    public IBrush? Fill
    {
        get => GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public IBrush? Track
    {
        get => GetValue(TrackProperty);
        set => SetValue(TrackProperty, value);
    }

    public IBrush? Marker
    {
        get => GetValue(MarkerProperty);
        set => SetValue(MarkerProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var width = Bounds.Width;
        var height = Bounds.Height;
        var radius = height / 2;
        context.DrawRectangle(Track, null, new Rect(0, 0, width, height), radius, radius);
        var level = Math.Clamp(Value, 0, 1) * width;
        if (level > 0)
        {
            context.DrawRectangle(Fill, null, new Rect(0, 0, Math.Max(level, height), height), radius, radius);
        }
        if (Peak > 0.02)
        {
            var x = Math.Clamp(Peak, 0, 1) * width;
            context.DrawRectangle(Marker, null, new Rect(Math.Max(0, x - 2), 0, 2, height));
        }
    }
}
