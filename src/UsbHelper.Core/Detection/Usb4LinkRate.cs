namespace UsbHelper.Core.Detection;

/// <summary>
/// The rate a USB4 link runs at now (#577): the speed of one lane and how many lanes it uses. A fact for the reader: it
/// never changes a count or a rating. Each system's backend maps its own readings to these values; a reading it cannot
/// map stays null and is never guessed. Owner rule (2026-12-07): shown only once Windows and macOS can both read it.
/// </summary>
/// <param name="LaneGbps">Gbps per lane: 10 or 20 (USB4 Gen 2 and Gen 3, one or two lanes), or 40 (Gen 4, two lanes).</param>
/// <param name="Lanes">Lanes used: 1 or 2. An asymmetric link uses 2, with one lane's pair turned around.</param>
/// <param name="Asymmetric">True for the USB4 version 2 asymmetric link at Gen 4: 120 Gbps one way, 40 the other.</param>
public sealed record Usb4LinkRate(int LaneGbps, int Lanes, bool Asymmetric)
{
    /// <summary>The rate for known values; null when a value is missing or not one USB4 defines.</summary>
    public static Usb4LinkRate? Create(int? laneGbps, int? lanes, bool asymmetric) =>
        (laneGbps, lanes, asymmetric) is (40, 2, _) or (10 or 20, 1 or 2, false)
            ? new Usb4LinkRate(laneGbps.Value, lanes.Value, asymmetric)
            : null;

    /// <summary>"40 Gbps (2 × 20)", or "120 / 40 Gbps (asymmetric)". Follows from the values, so not written to setup.json.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string Label => Asymmetric
        ? $"{3 * LaneGbps} / {LaneGbps} Gbps (asymmetric)"
        : $"{Lanes * LaneGbps} Gbps ({Lanes} × {LaneGbps})";
}
