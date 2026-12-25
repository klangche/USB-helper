using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.TextFormatting;
using UsbHelper.App.Resources;

namespace UsbHelper.App;

/// <summary>
/// A tree row's tier text, in a column as wide as the longest form of it ("Tier 0+0, 0 hubs in front"), so with digits
/// of one width "Tier" and the "h" of "hub" stand under each other on every row.
/// </summary>
public sealed class TierTextBlock : TextBlock
{
    protected override Type StyleKeyOverride => typeof(TextBlock);

    protected override Size MeasureOverride(Size availableSize)
    {
        var size = base.MeasureOverride(availableSize);
        var longest = string.Format(CultureInfo.CurrentCulture, Strings.NodeDepthTipHubs, "0+0", 0);
        using var layout = new TextLayout(longest, new Avalonia.Media.Typeface(FontFamily, FontStyle, FontWeight), FontSize, null,
            fontFeatures: FontFeatures);
        return string.IsNullOrEmpty(Text) ? size : size.WithWidth(Math.Max(size.Width, Math.Ceiling(layout.Width)));
    }
}
