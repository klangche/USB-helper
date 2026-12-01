using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;

namespace UsbHelper.App;

/// <summary>
/// A whole number with − and + buttons, for the philosophy wizard: no typing needed, but the box still takes a typed
/// value (such as "none"). Text is the answer as the wizard keeps it; empty means not stated.
/// </summary>
public sealed class NumberStepper : UserControl
{
    public static readonly StyledProperty<string?> TextProperty =
        AvaloniaProperty.Register<NumberStepper, string?>(nameof(Text), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<int> MinimumProperty = AvaloniaProperty.Register<NumberStepper, int>(nameof(Minimum));

    public static readonly StyledProperty<int> MaximumProperty = AvaloniaProperty.Register<NumberStepper, int>(nameof(Maximum), 20);

    private readonly TextBox box = new() { Width = 64, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

    public NumberStepper()
    {
        var minus = new Button { Content = "−", Width = 36, HorizontalContentAlignment = HorizontalAlignment.Center };
        var plus = new Button { Content = "+", Width = 36, HorizontalContentAlignment = HorizontalAlignment.Center };
        minus.Click += (_, _) => Step(-1);
        plus.Click += (_, _) => Step(+1);
        box.TextChanged += (_, _) =>
        {
            if (box.Text != Text)
            {
                Text = box.Text;
            }
        };
        Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { minus, box, plus } };
    }

    public string? Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }

    public int Minimum { get => GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }

    public int Maximum { get => GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }

    /// <summary>One up or down within the bounds; from empty or text, + starts at the minimum and − does nothing.</summary>
    public void Step(int by)
    {
        if (long.TryParse(Text?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var value))
        {
            // A value already outside the bounds steps by one towards them, never jumps.
            var next = value + by;
            if ((by > 0 && next <= Maximum) || (by < 0 && next >= Minimum))
            {
                Text = (value < Minimum ? Math.Max(next, Minimum) : next).ToString(CultureInfo.InvariantCulture);
            }
            else if (value > Maximum && by < 0)
            {
                Text = next.ToString(CultureInfo.InvariantCulture);
            }
        }
        else if (by > 0)
        {
            Text = Minimum.ToString(CultureInfo.InvariantCulture);
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TextProperty && box.Text != Text)
        {
            box.Text = Text;
        }
    }
}
