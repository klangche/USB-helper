using UsbHelper.App.Resources;
using UsbHelper.Core.Diagnostics;

namespace UsbHelper.App.ViewModels;

/// <summary>Colour and text for each connection status; the same on every operating system.</summary>
public static class StatusColors
{
    /// <summary>For tree items that have no connection line of their own (controllers, root hubs, ports).</summary>
    public const string None = "#00000000";

    /// <summary>The rows on the path to a hovered port (#266): a light blue that reads on both themes.</summary>
    public const string HoveredPath = "#332196F3";

    /// <summary>Tree lines with nothing below them that has a status.</summary>
    public const string Trunk = "#BDBDBD";

    public static string Hex(ConnectionStatus status) => status switch
    {
        ConnectionStatus.Green => "#2E7D32",
        ConnectionStatus.Grey => "#9E9E9E",
        ConnectionStatus.Orange => "#EF6C00",
        ConnectionStatus.Purple => "#8E24AA",
        ConnectionStatus.Red => "#C62828",
        _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };

    /// <summary>The status colour at a tenth of its strength: the background of a tree row that is not stable (#264).</summary>
    public static string Tint(ConnectionStatus status) => "#1A" + Hex(status)[1..];

    public static string Hex(StatusLabel label) => Hex(StatusLabels.Colour(label));

    /// <summary>The result word in the status field (#543).</summary>
    public static string Word(StatusLabel label) => label switch
    {
        StatusLabel.WithinLimits => Strings.WordWithinLimits,
        StatusLabel.NotEnoughEvidence => Strings.WordNotEnoughEvidence,
        StatusLabel.AboveRecommendation => Strings.WordAboveRecommendation,
        StatusLabel.Reconnected => Strings.WordReconnected,
        StatusLabel.ExceedsLimit => Strings.WordExceedsLimit,
        StatusLabel.FaultObserved => Strings.WordFaultObserved,
        StatusLabel.Missing => Strings.WordMissing,
        _ => throw new ArgumentOutOfRangeException(nameof(label)),
    };

    /// <summary>The explanation shown as a tool tip.</summary>
    public static string Text(StatusLabel label) => label switch
    {
        StatusLabel.WithinLimits => Strings.StatusWithinLimits,
        StatusLabel.NotEnoughEvidence => Strings.StatusNotEnoughEvidence,
        StatusLabel.AboveRecommendation => Strings.StatusAboveRecommendation,
        StatusLabel.Reconnected => Strings.StatusReconnected,
        StatusLabel.ExceedsLimit => Strings.StatusExceedsLimit,
        StatusLabel.FaultObserved => Strings.StatusFaultObserved,
        StatusLabel.Missing => Strings.StatusMissing,
        _ => throw new ArgumentOutOfRangeException(nameof(label)),
    };
}
