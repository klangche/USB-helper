using System.Globalization;
using System.Text;
using UsbHelper.Core.Detection;

namespace UsbHelper.App.ViewModels;

/// <summary>
/// The proof in a laptop report: what the app measured on this computer, in plain lines, so the hub count and tier
/// limit of a reported laptop can be checked against the zip before it enters the database. It holds only what the
/// system reported, never a guess: a value the system does not say reads "not reported".
/// </summary>
public static class ReportProof
{
    /// <summary>The proof text: the system, each controller with its tier limit and hidden hubs, and the hubs the system lists.</summary>
    public static string Text(IReadOnlyList<UsbNode> tree, string os, string app, string database)
    {
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"System: {os}. USB-helper {app}, {database}.");
        var controllers = tree.Where(node => node.Kind == UsbNodeKind.Controller).ToList();
        text.AppendLine(CultureInfo.InvariantCulture, $"Controllers: {controllers.Count}.");
        foreach (var controller in controllers)
        {
            var limit = controller.TierLimit is { } tiers ? $"tier limit {tiers}, so {controller.HiddenHubs} hub(s) inside the computer" : "tier limit not reported";
            text.AppendLine(CultureInfo.InvariantCulture, $"- {controller.Name}: {limit}; {Count(controller, UsbNodeKind.Hub)} hub(s) listed by the system.");
        }
        return text.ToString().TrimEnd();
    }

    private static int Count(UsbNode node, UsbNodeKind kind) =>
        node.Children.Sum(child => Count(child, kind)) + (node.Kind == kind ? 1 : 0);
}
