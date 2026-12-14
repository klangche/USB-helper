namespace UsbHelper.Core.Diagnostics;

/// <summary>
/// The kinds of operating system log event both Windows and macOS can report (#598, owner decision 2026-12-14): the same
/// kind and the same wording for the same event on both. A kind only one system can report is not here.
/// </summary>
public enum SystemLogEventKind
{
    /// <summary>A device went away without being ejected first (a drive pulled out).</summary>
    SurpriseRemoval,

    /// <summary>The system had to retry an input or output operation on the device.</summary>
    RetriedIo,

    /// <summary>The system reset the device.</summary>
    DeviceReset,
}

/// <summary>
/// One event read from the system log. <paramref name="NodeId"/> is the id of the tree node the backend matched it to, or
/// null when it could not: such an event is logged without a device, never guessed.
/// </summary>
public sealed record SystemLogEvent(DateTimeOffset Time, SystemLogEventKind Kind, string? NodeId)
{
    /// <summary>The one wording of the kind, shared by every backend.</summary>
    public static string Text(SystemLogEventKind kind) => kind switch
    {
        SystemLogEventKind.SurpriseRemoval => "removed without eject",
        SystemLogEventKind.RetriedIo => "had an input/output operation retried",
        SystemLogEventKind.DeviceReset => "was reset by the system",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}
