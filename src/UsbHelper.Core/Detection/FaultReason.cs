namespace UsbHelper.Core.Detection;

/// <summary>
/// Why a device or port is faulty, when both operating systems can tell (#593, #595): the same reason and the same wording
/// for the same device on Windows and macOS. Anything only one system can tell stays an unnamed problem text.
/// </summary>
public enum FaultReason
{
    /// <summary>The device is present but the system could not enumerate it (a failed enumeration).</summary>
    NotRecognized,

    /// <summary>The port or hub reported an over-current condition and cut the power to the device.</summary>
    Overcurrent,
}

/// <summary>The one wording of each <see cref="FaultReason"/>, shared by every backend.</summary>
public static class FaultReasons
{
    public static string Text(FaultReason reason) => reason switch
    {
        FaultReason.NotRecognized => "The device was not recognized: it failed to enumerate.",
        FaultReason.Overcurrent => "The device drew too much current: the port cut its power (overcurrent).",
        _ => throw new ArgumentOutOfRangeException(nameof(reason)),
    };
}
