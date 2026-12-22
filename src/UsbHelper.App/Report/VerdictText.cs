using System.Globalization;
using System.Text;
using UsbHelper.App.Resources;
using UsbHelper.App.ViewModels;

namespace UsbHelper.App.Report;

/// <summary>
/// The verdict as plain text, for the free "tree and verdict" text that is copied into an email: the overall result, each
/// checked system with its hub, tier and display checks, and the issues grouped by outcome. The same content as the PDF
/// summary, without layout, so it is free for everyone. Simulated and measured systems are listed as the PDF lists them.
/// </summary>
public static class VerdictText
{
    internal static string Render(ReportModel model)
    {
        var lines = new List<string> { Strings.ReportSummary, new('-', Strings.ReportSummary.Length) };
        lines.Add($"{Strings.ReportOverall}: {ReportPdf.Capitalized(StatusColors.Word(model.Overall))}");
        foreach (var profile in model.Profiles)
        {
            lines.Add($"{profile.Label} - {StatusColors.Word(profile.Overall)}");
            foreach (var check in profile.Checks)
            {
                var measured = check.Measured?.ToString(CultureInfo.InvariantCulture) ?? Strings.WordUnknown;
                lines.Add(check.Limit is { } limit
                    ? $"  {check.Name}: {measured} / {limit}"
                    : $"  {check.Name}: {measured}");
            }
        }
        if (model.Outcomes.Count > 0)
        {
            lines.Add("");
            lines.Add(Strings.ReportOutcomes);
            lines.AddRange(model.Outcomes);
        }
        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>The tree text, a blank line, then the verdict.</summary>
    internal static string WithTree(string tree, ReportModel model) =>
        new StringBuilder(tree).AppendLine().AppendLine().Append(Render(model)).ToString();
}
