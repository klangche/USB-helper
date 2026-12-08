namespace UsbHelper.Core.Detection;

/// <summary>
/// The rate a USB4 link runs at now (#577): the speed of one lane and how many lanes it uses. A fact for the reader: it
/// never changes a count or a rating. Each system's backend maps its own readings to these values; a reading it cannot
/// map stays null and is never guessed. Owner rule (2026-12-07): shown only once Windows and macOS can both read it.
/// </summary>
/// <param name="LaneGbps">Gbps per lane: 10, 20 or 40.</param>
/// <param name="Lanes">Lanes used: 1 or 2. An asymmetric link has 3 lanes one way and 1 the other.</param>
/// <param name="Asymmetric">True for a USB4 version 2 asymmetric link (for example 120 Gbps one way, 40 the other).</param>
public sealed record Usb4LinkRate(int LaneGbps, int Lanes, bool Asymmetric)
{
    /// <summary>The rate for known values; null when a value is missing or not one USB4 defines.</summary>
    public static Usb4LinkRate? Create(int? laneGbps, int? lanes, bool asymmetric) =>
        laneGbps is 10 or 20 or 40 && (asymmetric || lanes is 1 or 2)
            ? new Usb4LinkRate(laneGbps.Value, asymmetric ? 2 : lanes!.Value, asymmetric)
            : null;

    /// <summary>"40 Gbps (2 × 20)", or "120 / 40 Gbps (asymmetric)".</summary>
    public string Label => Asymmetric
        ? $"{3 * LaneGbps} / {LaneGbps} Gbps (asymmetric)"
        : $"{Lanes * LaneGbps} Gbps ({Lanes} × {LaneGbps})";
}
