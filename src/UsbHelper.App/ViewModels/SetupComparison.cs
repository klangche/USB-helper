using System.Globalization;
using UsbHelper.Core.Database;
using UsbHelper.Core.Export;

namespace UsbHelper.App.ViewModels;

/// <summary>
/// #523: the same room recorded on two machines (a Windows PC and a Mac) must be rated the same for every ticked
/// system under every philosophy; the host machine never changes the result. The CI parity test and Settings →
/// "Compare with a setup file..." both use this code.
/// </summary>
public static class SetupComparison
{
    /// <summary>
    /// Every philosophy and every system (all operating systems and chips, all computer files) judged on both setups'
    /// trees. One line per difference, naming the philosophy, the system, both ratings and their reasons; empty when
    /// the two give the same result everywhere.
    /// </summary>
    public static IReadOnlyList<string> Differences(HardwareDatabase database, SetupFile first, string firstName, SetupFile second, string secondName)
    {
        var left = Judge(database, first);
        var right = Judge(database, second);
        var lines = new List<string>();
        foreach (var (key, row) in left)
        {
            if (!right.TryGetValue(key, out var other))
            {
                lines.Add(string.Format(CultureInfo.InvariantCulture, "{0}: only judged for {1}", key, firstName));
            }
            else if (row.Word != other.Word || !row.Details.SequenceEqual(other.Details))
            {
                lines.Add(string.Format(CultureInfo.InvariantCulture, "{0}: {1} gives {2}{3}; {4} gives {5}{6}",
                    key, firstName, row.Word, Reasons(row), secondName, other.Word, Reasons(other)));
            }
        }
        lines.AddRange(right.Keys.Where(key => !left.ContainsKey(key)).Select(key => $"{key}: only judged for {secondName}"));
        return lines;
    }

    private static string Reasons(StatusRow row) => row.Details.Count == 0 ? "" : $" ({string.Join(" ", row.Details)})";

    // "Philosophy · system" to the row it gets, with the setup's tree loaded and every system ticked.
    private static Dictionary<string, StatusRow> Judge(HardwareDatabase database, SetupFile setup)
    {
        var window = new MainViewModel(database, [], setup.Computer, () => setup.Displays);
        window.Load(setup.Controllers);
        foreach (var option in window.OperatingSystems.Concat(window.Computers))
        {
            option.IsChecked = true;
        }
        var rows = new Dictionary<string, StatusRow>();
        foreach (var guide in window.Guides.Where(option => option.Guide != null))
        {
            guide.IsSelected = true;
            foreach (var row in window.StatusRows)
            {
                rows[$"{guide.Guide!.Name} · {row.Label}"] = row;
            }
        }
        return rows;
    }
}
