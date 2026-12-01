using System.Globalization;
using Avalonia.Data.Converters;

namespace UsbHelper.App;

/// <summary>
/// A wizard answer kept as text ("5", empty, "none") shown on a slider. Text that is not a whole number puts the slider at
/// its start; only a move by the user writes a number back, and 0 writes empty (not stated).
/// </summary>
public sealed class WholeNumberConverter : IValueConverter
{
    public static readonly WholeNumberConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string text && long.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var whole) ? (double)whole : 0d;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is double number && Math.Round(number) >= 1 ? Math.Round(number).ToString(CultureInfo.InvariantCulture) : "";
}
