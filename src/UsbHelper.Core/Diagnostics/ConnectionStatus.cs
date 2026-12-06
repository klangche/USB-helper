namespace UsbHelper.Core.Diagnostics;

/// <summary>
/// The colour of a connection line. Declared in order of precedence (owner decisions in #2 and #39): when several
/// apply, the later one wins, and over several profiles the worst one is shown.
/// </summary>
public enum ConnectionStatus
{
    /// <summary>Within limits: present, no observed fault, within every limit the profile knows (labels in <see cref="StatusLabel"/>, #543).</summary>
    Green,

    /// <summary>Not enough evidence: no profile is selected, or the profile knows no limit to judge it by.</summary>
    Grey,

    /// <summary>Above recommendation (such as <c>recommended_tiers</c>) but within the maximum, or reconnected this session.</summary>
    Orange,

    /// <summary>Exceeds limit: a maximum is exceeded; or fault observed: the operating system reports an error on a connection that is still present.</summary>
    Purple,

    /// <summary>Missing: a device seen earlier in this session is no longer present.</summary>
    Red,
}
