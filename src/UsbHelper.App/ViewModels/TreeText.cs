using System.Text;
using UsbHelper.App.Resources;

namespace UsbHelper.App.ViewModels;

/// <summary>
/// The tree as plain text (#134), as the window shows it: each row with its badges in brackets, its name, the result word
/// after " - " and its notes in parentheses. Collapsed items are written out too. ASCII tree lines, so the text survives
/// an email and is easy to edit by hand.
/// </summary>
public static class TreeText
{
    /// <summary>
    /// The tree, after a header with the company, room and licensed email (#230) when any of them is given; each is
    /// null or empty when not set.
    /// </summary>
    public static string Render(NodeViewModel root, string? companyName = null, string? roomName = null, string? licensedTo = null)
    {
        var lines = new List<string>();
        foreach (var (label, value) in new[] { ("Company", companyName), ("Room", roomName), ("Licensed to", licensedTo) })
        {
            if (!string.IsNullOrEmpty(value))
            {
                lines.Add($"{label}: {value}");
            }
        }
        if (lines.Count > 0)
        {
            lines.Add("");
        }
        lines.Add(Row(root));
        AddChildren(root, "", lines);
        return string.Join(Environment.NewLine, lines);
    }

    private static void AddChildren(NodeViewModel item, string indent, List<string> lines)
    {
        foreach (var (child, last) in item.WrittenChildren)
        {
            lines.Add(indent + (last ? "`-- " : "|-- ") + Row(child));
            AddChildren(child, indent + (last ? "    " : "|   "), lines);
        }
    }

    private static string Row(NodeViewModel item)
    {
        var row = new StringBuilder();
        if (item.MarkBadge is { } mark)
        {
            row.Append('[').Append(mark).Append("] ");
        }
        if (item.IsDisplay)
        {
            row.Append('[').Append(Strings.DisplayBadge).Append("] ");
        }
        row.Append(item.WrittenText);
        if (item.PortType is { } portType)
        {
            row.Append(" [").Append(portType).Append(']');
        }
        if (item.StatusWord is { } word)
        {
            row.Append(" - ").Append(word);
        }
        if (item.WarningBadge is { } warning)
        {
            row.Append(" ⚠ ").Append(item.TestWarning ?? warning); // #296: as in the tree, with every test warning.
        }
        foreach (var note in new[] { item.DisplayNote, item.Counts }.OfType<string>().Concat(item.LimitBadges.Select(badge => badge.Text)).Concat(item.CableNoteLines))
        {
            row.Append(" (").Append(note).Append(')');
        }
        return row.ToString();
    }
}
