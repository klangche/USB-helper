namespace UsbHelper.Core.Detection;

/// <summary>
/// The speed a device's link runs at now, as the operating system reports it (#524). A fact for the reader: it never
/// changes a count or a rating. Windows does not tell 10 from 20 Gbps, so both are <see cref="SuperPlus"/> on every
/// system, and a setup reads the same from Windows and macOS.
/// </summary>
public enum UsbLinkSpeed
{
    /// <summary>USB 1 low speed, 1.5 Mbps.</summary>
    Low,

    /// <summary>USB 1 full speed, 12 Mbps.</summary>
    Full,

    /// <summary>USB 2 high speed, 480 Mbps.</summary>
    High,

    /// <summary>USB 3 SuperSpeed, 5 Gbps.</summary>
    Super,

    /// <summary>USB 3 SuperSpeed+, 10 Gbps or more.</summary>
    SuperPlus,
}
