using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace UsbHelper.App;

/// <summary>
/// A slider whose filled track shows where the value is now (<see cref="Level"/>), while the knob shows where it is heading
/// (<see cref="RangeBase.Value"/>). The theme's own track is hidden by the "glide" styles and this draws one in its place.
/// </summary>
public sealed class GlideSlider : Slider
{
    public static readonly StyledProperty<double> LevelProperty = AvaloniaProperty.Register<GlideSlider, double>(nameof(Level));
    public static readonly StyledProperty<IBrush?> FillProperty = AvaloniaProperty.Register<GlideSlider, IBrush?>(nameof(Fill), Brushes.SteelBlue);
    public static readonly StyledProperty<IBrush?> RailProperty =
        AvaloniaProperty.Register<GlideSlider, IBrush?>(nameof(Rail), new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.FromArgb(64, 128, 128, 128)));

    private const double BarHeight = 4;

    private Track? track;

    static GlideSlider() => AffectsRender<GlideSlider>(LevelProperty, FillProperty, RailProperty, ValueProperty, MinimumProperty, MaximumProperty, BoundsProperty, IsEffectivelyEnabledProperty);

    protected override Type StyleKeyOverride => typeof(Slider);

    public double Level { get => GetValue(LevelProperty); set => SetValue(LevelProperty, value); }

    public IBrush? Fill { get => GetValue(FillProperty); set => SetValue(FillProperty, value); }

    public IBrush? Rail { get => GetValue(RailProperty); set => SetValue(RailProperty, value); }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        track = e.NameScope.Find<Track>("PART_Track");
        if (track != null)
        {
            track.LayoutUpdated += (_, _) => InvalidateVisual();
        }
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (track?.Thumb is not { } thumb || track.TranslatePoint(default, this) is not { } origin || Maximum <= Minimum)
        {
            return;
        }
        // The bar runs between the two places the knob's middle can be, so a settled fill ends exactly under the knob.
        var start = origin.X + (thumb.Bounds.Width / 2);
        var length = Math.Max(0, track.Bounds.Width - thumb.Bounds.Width);
        var middle = origin.Y + (track.Bounds.Height / 2);
        var share = Math.Clamp((Level - Minimum) / (Maximum - Minimum), 0, 1);
        var half = BarHeight / 2;
        context.DrawRectangle(Rail, null, new Rect(start - half, middle - half, length + BarHeight, BarHeight), half, half);
        if (!IsEffectivelyEnabled)
        {
            return;
        }
        context.DrawRectangle(Fill, null, new Rect(start - half, middle - half, (length * share) + BarHeight, BarHeight), half, half);
    }
}
