namespace UsbHelper.Core.Diagnostics;

/// <summary>
/// The word a status is shown with (owner decision in #543): what the app knows, not more. Orange and purple each have
/// two: an observed reconnect or fault is told apart from a predicted limit.
/// </summary>
public enum StatusLabel
{
    /// <summary>Green: within every limit of the philosophy, no observed fault.</summary>
    WithinLimits,

    /// <summary>Grey: no profile, or no limit to judge by.</summary>
    NotEnoughEvidence,

    /// <summary>Orange: above a <c>recommended</c>.</summary>
    AboveRecommendation,

    /// <summary>Orange: unplugged and back in this session.</summary>
    Reconnected,

    /// <summary>Purple: above a <c>max</c> (predicted).</summary>
    ExceedsLimit,

    /// <summary>Purple: the operating system reports an error on the port or device.</summary>
    FaultObserved,

    /// <summary>Red: seen earlier in this session and no longer present.</summary>
    Missing,
}

public static class StatusLabels
{
    /// <param name="fault">The operating system reports an error: a purple status is then "Fault observed".</param>
    /// <param name="reconnected">Unplugged and back: an orange status is then "Reconnected".</param>
    public static StatusLabel Of(ConnectionStatus status, bool fault = false, bool reconnected = false) => status switch
    {
        ConnectionStatus.Green => StatusLabel.WithinLimits,
        ConnectionStatus.Grey => StatusLabel.NotEnoughEvidence,
        ConnectionStatus.Orange => reconnected ? StatusLabel.Reconnected : StatusLabel.AboveRecommendation,
        ConnectionStatus.Purple => fault ? StatusLabel.FaultObserved : StatusLabel.ExceedsLimit,
        ConnectionStatus.Red => StatusLabel.Missing,
        _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };

    /// <summary>The label of the report's overall result: an observed fault or reconnect anywhere says so.</summary>
    public static StatusLabel Of(DiagnosticReport report) => Of(report.Overall, report.Faults.Count > 0, report.Reconnects.Count > 0);

    /// <summary>The label of one connection line; null when the report has no status for it.</summary>
    public static StatusLabel? Of(DiagnosticReport report, string id) => report.Connections.TryGetValue(id, out var status)
        ? Of(status, report.Faults.Contains(id), report.Reconnects.Contains(id))
        : null;

    public static ConnectionStatus Colour(StatusLabel label) => label switch
    {
        StatusLabel.WithinLimits => ConnectionStatus.Green,
        StatusLabel.NotEnoughEvidence => ConnectionStatus.Grey,
        StatusLabel.AboveRecommendation or StatusLabel.Reconnected => ConnectionStatus.Orange,
        StatusLabel.ExceedsLimit or StatusLabel.FaultObserved => ConnectionStatus.Purple,
        StatusLabel.Missing => ConnectionStatus.Red,
        _ => throw new ArgumentOutOfRangeException(nameof(label)),
    };
}
