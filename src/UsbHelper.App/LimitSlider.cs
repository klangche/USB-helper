using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;

namespace UsbHelper.App;

/// <summary>
/// A slider over a wizard answer kept as text ("5", empty, "none"). Only a move by the user writes it: a value the slider
/// cannot show (above its end, "none") shows at the end or the start and stays as it is. 0 means not stated (empty).
/// </summary>
public sealed class LimitSlider : Slider
{
    public static readonly StyledProperty<string?> TextProperty =
        AvaloniaProperty.Register<LimitSlider, string?>(nameof(Text), defaultBindingMode: BindingMode.TwoWay);

    private bool showing;

    protected override Type StyleKeyOverride => typeof(Slider);

    public string? Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TextProperty || change.Property == MaximumProperty)
        {
            Show();
        }
        else if (change.Property == ValueProperty && !showing)
        {
            var number = (long)Math.Round(Value);
            if (number != Shown())
            {
                Text = number >= 1 ? number.ToString(CultureInfo.InvariantCulture) : "";
            }
        }
    }

    // What the text shows as: its number up to the end, else the start.
    private long Shown() =>
        long.TryParse(Text?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? Math.Min(number, (long)Maximum) : 0;

    private void Show()
    {
        showing = true;
        Value = Shown();
        showing = false;
    }
}
