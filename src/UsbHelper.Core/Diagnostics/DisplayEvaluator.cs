using UsbHelper.Core.Database;
using UsbHelper.Core.Detection;

namespace UsbHelper.Core.Diagnostics;

/// <summary>
/// Display rules, separate from the topology limits. Never infers a display count from ports, never assumes a
/// USB-C port carries video, and never calculates bandwidth. Which physical port a monitor uses is not detected.
/// </summary>
internal static class DisplayEvaluator
{
    private static readonly (string Field, string Label)[] Capabilities =
    [
        ("displayport_alt_mode", "DisplayPort Alt Mode"),
        ("displayport_mst", "DisplayPort MST"),
        ("usb4", "USB4"),
        ("native_displayport", "DisplayPort output"),
        ("hdmi", "HDMI output"),
        ("displaylink", "DisplayLink"),
    ];

    /// <summary>
    /// Adds the display findings and returns the check and its share of the overall status: unstable above
    /// <c>displays.max_external</c>, potentially unstable for a documented DisplayLink limitation. Unknown values are
    /// findings only (owner decision in #39).
    /// </summary>
    public static (DisplayCheck Check, ConnectionStatus Contribution) Evaluate(
        IReadOnlyList<UsbNode> tree, ResolvedProfile? profile, int? externalDisplays, string computer, List<Finding> findings, bool measured = true)
    {
        var contribution = ConnectionStatus.Green;
        var maxValue = profile?.Find("displays.max_external");
        var max = maxValue?.Scalar as long?;
        var verified = max != null && DiagnosticEvaluator.IsVerified(profile, maxValue!);
        var state = externalDisplays == null ? LimitState.Unknown
            : externalDisplays == 0 ? LimitState.Within
            : max == null ? LimitState.Unknown
            : externalDisplays > max ? LimitState.Exceeded
            : LimitState.Within;

        if (externalDisplays == null)
        {
            findings.Add(new Finding(FactKind.Unknown, DiagnosticEvaluator.ComputerId, computer,
                "The number of external displays is not known."));
        }
        else
        {
            findings.Add(new Finding(FactKind.DetectedFact, DiagnosticEvaluator.ComputerId, computer,
                $"{externalDisplays} external displays are active (DisplayLink and wireless displays not counted)."));
        }

        if (externalDisplays > 0)
        {
            var source = maxValue == null ? "" : $" ({maxValue.File})";
            if (max == null)
            {
                // The displays are plugged into this computer, so a missing limit is only evidence missing for this computer
                // (owner, 2026-12-15): a system judged by database values, such as Windows AMD on a Mac, never owned them.
                if (measured)
                {
                    findings.Add(new Finding(FactKind.Unknown, DiagnosticEvaluator.ComputerId, computer, $"displays.max_external is unknown{source}."));
                }
            }
            else
            {
                findings.Add(new Finding(verified ? FactKind.VerifiedDatabaseFact : FactKind.Unknown, DiagnosticEvaluator.ComputerId, computer,
                    verified ? $"displays.max_external = {max}{source}." : $"displays.max_external = {max} comes from an unverified profile{source}; it is not confirmed."));
            }
            if (state == LimitState.Exceeded)
            {
                findings.Add(new Finding(FactKind.PredictedRisk, DiagnosticEvaluator.ComputerId, computer,
                    $"{externalDisplays} external displays are active; displays.max_external is {max}{(verified ? "" : " (unverified limit)")}.")
                {
                    Brief = $"{externalDisplays} external displays are active; displays.max_external is {max}.",
                });
                contribution = ConnectionStatus.Purple;
            }
        }

        var ports = profile?.Find("ports")?.Fields ?? new Dictionary<string, ProfileValue>();
        foreach (var (name, port) in ports)
        {
            var kind = DiagnosticEvaluator.IsVerified(profile, port) ? FactKind.VerifiedDatabaseFact : FactKind.Unknown;
            var subject = port.Fields.TryGetValue("location", out var location) && location.Scalar is string place
                ? $"Port {name} ({place})"
                : $"Port {name}";
            var (known, unknown) = Describe(port);
            if (known.Count > 0)
            {
                findings.Add(new Finding(kind, DiagnosticEvaluator.ComputerId, subject, string.Join("; ", known) + "."));
            }
            if (unknown.Count > 0)
            {
                findings.Add(new Finding(FactKind.Unknown, DiagnosticEvaluator.ComputerId, subject, $"Unknown: {string.Join(", ", unknown)}."));
            }
            foreach (var limitation in port.Find("limitations")?.Items ?? [])
            {
                findings.Add(new Finding(kind, DiagnosticEvaluator.ComputerId, subject, (string)limitation.Scalar!));
            }
        }
        foreach (var restriction in profile?.Find("displays.restrictions")?.Items ?? [])
        {
            findings.Add(new Finding(DiagnosticEvaluator.IsVerified(profile, restriction) ? FactKind.VerifiedDatabaseFact : FactKind.Unknown,
                DiagnosticEvaluator.ComputerId, computer, (string)restriction.Scalar!));
        }

        var adapters = DiagnosticEvaluator.AllNodes(tree).Where(node => node.IsDisplayLink).ToList();
        foreach (var adapter in adapters)
        {
            findings.Add(new Finding(FactKind.DetectedFact, adapter.Id, adapter.Name,
                "DisplayLink adapter: its displays use the DisplayLink driver, not the computer's own video outputs."));
        }
        var support = ports.Values.Select(port => port.Find("displaylink")).Where(value => value?.Kind == ValueKind.Boolean).ToList();
        if (adapters.Count > 0 && !support.Any(value => (bool)value!.Scalar!))
        {
            // A risk only when every port says "no"; if some ports do not say, support is unknown.
            if (support.Count > 0 && support.Count == ports.Count)
            {
                findings.Add(new Finding(FactKind.PredictedRisk, DiagnosticEvaluator.ComputerId, computer,
                    "A DisplayLink adapter is connected, but the computer profile marks no port as supporting DisplayLink."));
                contribution = Max(contribution, ConnectionStatus.Orange);
            }
            else
            {
                findings.Add(new Finding(FactKind.Unknown, DiagnosticEvaluator.ComputerId, computer,
                    "A DisplayLink adapter is connected; whether this computer supports DisplayLink is unknown."));
            }
        }

        var check = new DisplayCheck(externalDisplays, max, verified, maxValue?.File, state, adapters.Select(adapter => adapter.Id).ToList());
        return (check, contribution);
    }

    /// <summary>The displays MST drives on one chain (owner 2026-12-11); more on the same chain need DisplayLink.</summary>
    public const int MstDisplaysPerChain = 2;

    /// <summary>The warning on a DisplayPort display past <see cref="MstDisplaysPerChain"/> when MST is supported.</summary>
    public const string MstChainMessage = "⚠ MST drives 2 displays on one chain: a third display on the same chain needs DisplayLink.";

    /// <summary>
    /// The "No MST" rule (owner decision in #144): when the profile says <c>displays.mst: false</c> and more than one
    /// external DisplayPort display is active (DisplayPort or DisplayPort over USB4/Thunderbolt; DisplayLink, HDMI and
    /// built-in displays never count), the first is judged as usual (green) and every further one is potentially
    /// duplicated, because without MST it can only duplicate; it stays green and the profile gets a "No MST" warning (#296). Unknown MST is a finding only. Returns each judged monitor's
    /// status by monitor id. The message names the profile's computer, which need not be the one running the app.
    /// </summary>
    public static IEnumerable<(string Monitor, ConnectionStatus Status)> Mst(
        ResolvedProfile? profile, IReadOnlyList<DisplayMonitor> monitors, string computer, List<Finding> findings, Guide? guide = null)
    {
        var displayPort = monitors.Where(monitor => monitor.Output is MonitorOutput.DisplayPort or MonitorOutput.UsbTunnel).ToList();
        if (displayPort.Count < 2 || profile == null)
        {
            yield break;
        }
        // A computer file may state MST as a hardware fact; otherwise the guide's mst (1 or 0) for the platform and chip.
        var mst = profile.Find("displays.mst");
        bool? supported = mst?.Scalar as bool?;
        var verified = mst != null && DiagnosticEvaluator.IsVerified(profile, mst);
        var file = mst?.File;
        if (mst == null && guide?.Mst(profile.Platform, profile.Chip) is { } fromGuide)
        {
            supported = fromGuide.Number is { } number ? number == 1 : null;
            verified = fromGuide.Guide.Verified;
            file = fromGuide.Value.File;
        }
        if (supported == null)
        {
            var source = file == null ? "" : $" ({file})";
            findings.Add(new Finding(FactKind.Unknown, DiagnosticEvaluator.ComputerId, computer,
                $"{displayPort.Count} DisplayPort displays are active; whether {computer} supports MST (displays.mst) is unknown{source}."));
            yield break;
        }
        if (supported.Value)
        {
            // Owner 2026-12-11: MST drives two displays on one chain; more on the same chain need DisplayLink. The port a
            // display uses is not detected, so each DisplayPort display past the second is told; it stays green.
            foreach (var monitor in displayPort.Skip(MstDisplaysPerChain))
            {
                findings.Add(new Finding(FactKind.PredictedRisk, monitor.Id, monitor.Name ?? "Monitor", MstChainMessage));
            }
            yield break;
        }
        // Owner decision 2026-11-17 (#296): a duplicated display is not unstable. Every display stays green; the
        // profile is flagged with a warning instead.
        yield return (displayPort[0].Id, ConnectionStatus.Green);
        foreach (var monitor in displayPort.Skip(1))
        {
            var message = $"⚠ No MST on {computer}: this display is duplicated. Use a second USB-C port or DisplayLink to extend it.";
            findings.Add(new Finding(FactKind.PredictedRisk, monitor.Id, monitor.Name ?? "Monitor",
                verified ? message : $"{message} (displays.mst comes from an unverified profile, {file})")
            {
                Brief = message,
            });
            yield return (monitor.Id, ConnectionStatus.Green);
        }
    }

    // Only the fields the profile sets are described; an omitted field is not claimed either way. Fields set to
    // null are returned separately, so they are reported as unknown rather than as database facts.
    private static (List<string> Known, List<string> Unknown) Describe(ProfileValue port)
    {
        var known = new List<string>();
        var unknown = new List<string>();
        if (port.Find("usb") is { } usb)
        {
            (usb.Kind == ValueKind.String ? known : unknown).Add(usb.Kind == ValueKind.String ? $"USB: {usb.Scalar}" : "USB");
        }
        if (port.Find("thunderbolt") is { } thunderbolt)
        {
            (thunderbolt.Kind == ValueKind.Integer ? known : unknown).Add(thunderbolt.Kind == ValueKind.Integer ? $"Thunderbolt {thunderbolt.Scalar}" : "Thunderbolt");
        }
        foreach (var (field, label) in Capabilities)
        {
            if (port.Find(field) is { } value)
            {
                if (value.Kind == ValueKind.Boolean)
                {
                    known.Add($"{label}: {((bool)value.Scalar! ? "yes" : "no")}");
                }
                else
                {
                    unknown.Add(label);
                }
            }
        }
        return (known, unknown);
    }

    private static ConnectionStatus Max(ConnectionStatus a, ConnectionStatus b) => a > b ? a : b;
}
