using System.Globalization;
using System.Text;
using UsbHelper.Core.Detection;
using UsbHelper.Core.Topology;

namespace UsbHelper.Core.Database;

/// <summary>
/// Writes this computer as a computer profile for the developers: what was detected, its platform and chip family
/// (it inherits their facts; limits are in the guide files) and the status unverified. It loads as a valid profile; its id is computed from manufacturer and model.
/// The facts the computer measures about itself are in it (#525), so its file rates a room the same from any host: the
/// hubs inside the computer, each controller's tier limit and the operating system version. Never company or personal
/// data (owner, 2026-12-03): no company name, licence email, logo, machine name or room name.
/// </summary>
public static class ComputerProfileExport
{
    /// <param name="computer">Manufacturer and model must be known.</param>
    /// <param name="externalDisplays">Active external displays; null when unknown.</param>
    /// <param name="operatingSystem">The operating system and its version, for example "macOS 26.2"; null when unknown.</param>
    public static string ToYaml(ComputerIdentity computer, IReadOnlyList<UsbNode> tree, int? externalDisplays, string appVersion, DateOnly date,
        string? operatingSystem = null)
    {
        var day = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var displays = externalDisplays?.ToString(CultureInfo.InvariantCulture) ?? "unknown";
        var notes = new List<string>
        {
            $"Exported by USB-helper {appVersion} on {day}.",
            $"Detected: USB controllers: {tree.Count}, external hubs: {TopologyCounts.PerBus(tree).HubsText}, active external displays: {displays}.",
        };
        // Numbered, not named: Windows names controllers in the user's language, the notes are in English.
        notes.AddRange(tree.Select((controller, index) =>
            $"USB controller {index + 1}: root hub ports: {controller.Children.Sum(rootHub => rootHub.Children.Count)}"
            + (controller.TierLimit is { } limit ? string.Create(CultureInfo.InvariantCulture, $", tier limit {limit} (measured).") : ".")));
        if (operatingSystem != null)
        {
            notes.Add($"Operating system: {operatingSystem}.");
        }
        if (SeenComputerHubs(tree) is { } seen)
        {
            notes.Add(seen.Min == seen.Max
                ? string.Create(CultureInfo.InvariantCulture, $"Hubs inside the computer in front of the ports with a device: {seen.Max} (measured; ports without a device were not seen).")
                : string.Create(CultureInfo.InvariantCulture, $"Hubs inside the computer in front of the ports with a device: {seen.Min} to {seen.Max} (measured; ports without a device were not seen)."));
        }
        var computerHubs = TierLimitHubs(tree);

        var yaml = new StringBuilder();
        yaml.AppendLine("# Computer profile exported by USB-helper. Send this file to the USB-helper developers.");
        // The detected platform profile id is the platform file and the chip, for example "macos-apple-silicon"; the
        // detected ids (windows-*, macos-*) have no dash in the platform part.
        var dash = computer.Platform?.IndexOf('-') ?? -1;
        if (dash <= 0)
        {
            yaml.AppendLine("# Choose 'platform' (a file in v4/platforms/ on the database branch) and 'chip_family' (one of its chips).");
        }
        yaml.AppendLine($"platform: {Text(dash > 0 ? computer.Platform![..dash] : null)}");
        yaml.AppendLine($"chip_family: {Text(dash > 0 ? computer.Platform![(dash + 1)..] : null)}");
        yaml.AppendLine($"manufacturer: {Text(computer.Manufacturer)}");
        yaml.AppendLine($"model: {Text(computer.Model)}");
        yaml.AppendLine($"chip: {Text(computer.Chip)}");
        if (computerHubs is { } hubs)
        {
            yaml.AppendLine("# Measured on this computer from every controller's tier limit: the hubs inside it, in front of every port.");
            yaml.AppendLine(string.Create(CultureInfo.InvariantCulture, $"computer_hubs: {hubs}"));
        }
        yaml.AppendLine("displays:");
        yaml.AppendLine("  max_external: null");
        yaml.AppendLine("notes:");
        foreach (var note in notes)
        {
            yaml.AppendLine($"  - {Text(note)}");
        }
        yaml.AppendLine("sources: []");
        yaml.AppendLine("verification:");
        yaml.AppendLine("  status: unverified");
        yaml.AppendLine("  last_checked: null");
        return yaml.ToString();
    }

    /// <summary>
    /// The hubs inside the computer from the tier limit (#525, macOS): a fact for every port, so it is written as
    /// <c>computer_hubs</c>. Only when every controller reports a limit and all agree, as the window's computer line (#522).
    /// </summary>
    internal static int? TierLimitHubs(IReadOnlyList<UsbNode> tree) =>
        tree.Count > 0 && tree.All(controller => controller.TierLimit != null)
        && tree.Select(controller => controller.HiddenHubs).Distinct().ToList() is [var hidden] ? hidden : null;

    /// <summary>
    /// The fewest and most hubs inside the computer in front of the ports where the system says it saw them all (#525,
    /// Windows). Only the ports with a device are seen, so it is a note, never <c>computer_hubs</c>: an empty port behind
    /// an internal hub would make a written value too low. Null when no port was measured.
    /// </summary>
    internal static (int Min, int Max)? SeenComputerHubs(IReadOnlyList<UsbNode> tree)
    {
        var seen = TopologyCounts.Paths(tree).Values.Where(path => path.ComputerHubsMeasured && !path.BuiltIn).Select(path => path.ComputerHubs.Count).ToList();
        return seen.Count > 0 ? (seen.Min(), seen.Max()) : null;
    }

    /// <summary>
    /// <c>&lt;manufacturer&gt;-&lt;model&gt;.yaml</c>, with every character a file name cannot hold replaced by a dash;
    /// <c>computer.yaml</c> when nothing is left. The save dialog lets the user change it.
    /// </summary>
    public static string FileName(ComputerIdentity computer)
    {
        var name = new StringBuilder();
        foreach (var c in $"{computer.Manufacturer} {computer.Model}")
        {
            name.Append(char.IsLetterOrDigit(c) || c is '.' or '_' ? c : '-');
        }
        var collapsed = string.Join('-', name.ToString().Split('-', StringSplitOptions.RemoveEmptyEntries));
        return collapsed.Trim('.').Length == 0 ? "computer.yaml" : $"{collapsed}.yaml";
    }

    // Double-quoted YAML text, or null. Control characters, line separators and the byte order mark are written as
    // \uXXXX escapes: written as is, they would break the line structure or be dropped by the parser.
    private static string Text(string? value)
    {
        if (value == null)
        {
            return "null";
        }
        var text = new StringBuilder("\"");
        foreach (var c in value)
        {
            text.Append(c switch
            {
                '\\' => "\\\\",
                '"' => "\\\"",
                _ when char.IsControl(c) || c is '\u2028' or '\u2029' or '\uFEFF' => $"\\u{(int)c:X4}",
                _ => c.ToString(),
            });
        }
        return text.Append('"').ToString();
    }
}
