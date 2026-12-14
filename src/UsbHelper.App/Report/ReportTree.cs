using SkiaSharp;
using UsbHelper.App.Resources;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.Diagnostics;

namespace UsbHelper.App.Report;

/// <summary>
/// The USB tree in the report: vector connector lines, a status mark and word per row, and the badges and notes
/// <see cref="TreeText"/> writes, and at the right the kind badge and the tier as in the window. Notes that do not fit
/// after the name and the limit markings go on lines of their own under the row, wrapped, never cut; a name too long for
/// its row wraps onto the lines under it too, and the status word's column is as wide as the widest word. The tree
/// starts on a new page when it does not fit the rest of the current one (#247); a tree taller than a page is scaled
/// down to fit one page, to 70% at the least. Only a tree that does not fit at 70% continues on the next pages, after a
/// small "USB tree (continued)" heading; a row is never split.
/// </summary>
internal static class ReportTree
{
    private const float Row = 14;
    private const float NoteLine = 10;
    private const float Step = 12;
    private const float Mark = 2.6f;
    private static float? statusWidth;
    private const float MinScale = 0.7f;
    private static readonly SKColor Connector = SKColor.Parse(StatusColors.Trunk);
    private static readonly SKColor Badge = SKColor.Parse("#9A9A9A");
    private static readonly TextStyle BadgeText = new(ReportFace.Medium, 6.5f, ReportPdf.Muted, 0.2f);
    private static readonly TextStyle KindText = BadgeText.With(SKColors.White);
    private static readonly TextStyle Note = ReportPdf.Table.With(ReportPdf.Muted);

    public static void Place(ReportLayout layout, IReadOnlyList<ReportRow> rows)
    {
        // The height a page holds below the heading, a little less, so rounding never pushes the last row over.
        var room = ReportLayout.Bottom - ReportLayout.Top - ReportPdf.HeadingHeight - 0.5f;
        var scale = Math.Clamp(room / Height(rows, 1), MinScale, 1);
        // Drawn scaled about the left margin over a wider page, so the scaled tree still spans the text width.
        var right = Right(scale);
        ReportPdf.Heading(layout, Strings.ReportTree, Math.Min(Height(rows, scale), room));
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var hasChildren = i + 1 < rows.Count && rows[i + 1].Level > row.Level;
            var text = Lines(row, right);
            layout.Place(RowHeight(text) * scale, (canvas, top) =>
            {
                canvas.Save();
                canvas.Translate(ReportLayout.Left, top);
                canvas.Scale(scale);
                canvas.Translate(-ReportLayout.Left, -top);
                Draw(canvas, row, text, hasChildren, top, right);
                canvas.Restore();
            }, () => layout.Place(24,
                (canvas, top) => ReportPdf.Strong.With(ReportPdf.Muted).Draw(canvas, Strings.ReportTreeContinued, ReportLayout.Left, top + 10)));
        }
    }

    // The status word's column: the widest word and a gap, so "Above recommendation" never runs into the tier. Measured
    // once, under the report's font lock.
    private static float StatusWidth => statusWidth ??=
        Enum.GetValues<StatusLabel>().Max(label => ReportPdf.Table.Measure(ReportPdf.Capitalized(StatusColors.Word(label)))) + 10;

    // The name's lines (more than one only when it does not fit its row), the notes after the name, and the lines under
    // the row: the notes that do not fit after it and the limit markings, wrapped, never cut.
    private sealed record RowText(IReadOnlyList<string> Name, string Notes, IReadOnlyList<string> Below);

    // The right edge of the tree before it is scaled by <paramref name="scale"/>.
    private static float Right(float scale) => ReportLayout.Left + ReportLayout.Width / scale;

    // The tree's height on the page at <paramref name="scale"/>.
    private static float Height(IReadOnlyList<ReportRow> rows, float scale) => rows.Sum(row => RowHeight(Lines(row, Right(scale)))) * scale;

    private static float RowHeight(RowText text) => Row + (text.Name.Count - 1 + text.Below.Count) * NoteLine;

    private static RowText Lines(ReportRow row, float right)
    {
        // The name wraps at spaces in the room left of the tier; a single word longer than that is cut.
        var room = NameEnd(row, right) - TextX(row) - BadgesWidth(row);
        IReadOnlyList<string> name = Name(row).Measure(row.Text) <= room
            ? [row.Text]
            : [.. Name(row).Wrap(row.Text, room).Select(line => Name(row).Fit(line, room))];
        var notes = string.Join(" · ", row.Notes);
        var inline = notes.Length == 0
            || (name.Count == 1 && TextX(row) + Name(row).Measure(row.Text) + BadgesWidth(row) + 8 + Note.Measure(notes) <= NameEnd(row, right));
        IEnumerable<string> below = inline ? row.Limits : [notes, .. row.Limits];
        return new(name, inline ? notes : "", [.. below.SelectMany(line => Note.Wrap(line, right - TextX(row)))]);
    }

    // The centre of a row's mark at tree level <paramref name="level"/>.
    private static float MarkX(int level) => ReportLayout.Left + Mark + level * Step;

    private static float TextX(ReportRow row) => MarkX(row.Level) + 7;

    // Where the name, badges and notes end: the kind, the tier and the status word are right of it.
    private static float NameEnd(ReportRow row, float right) => right - StatusWidth - (TierWidth(row) is var tier and > 0 ? tier + 8 : 0);

    // The kind badge and the tier, as at the right of the window's row.
    private static float TierWidth(ReportRow row) =>
        row.Tier is not { } tier ? 0 : Note.Measure(tier) + (row.Kind is { } kind ? BadgeText.Measure(kind) + 6 + 4 : 0);

    // The host and the controllers stand out a little.
    private static TextStyle Name(ReportRow row) => row.Level <= 1 ? ReportPdf.Table with { Face = ReportFace.Medium } : ReportPdf.Table;

    private static IReadOnlyList<string> Badges(ReportRow row) => row.PortType is { } portType ? [.. row.Badges, portType] : row.Badges;

    private static float BadgesWidth(ReportRow row) => Badges(row).Sum(badge => BadgeText.Measure(badge) + 11);

    private static void Draw(SKCanvas canvas, ReportRow row, RowText text, bool hasChildren, float top, float right)
    {
        var middle = top + Row / 2;
        var bottom = top + RowHeight(text);
        using var line = ReportPdf.Line(Connector, 0.6f);
        for (var i = 0; i < row.Guides.Count; i++)
        {
            if (row.Guides[i])
            {
                canvas.DrawLine(MarkX(i), top, MarkX(i), bottom, line);
            }
        }
        var x = MarkX(row.Level);
        if (row.Level > 0)
        {
            var trunk = MarkX(row.Level - 1);
            canvas.DrawLine(trunk, top, trunk, row.IsLast ? middle : bottom, line);
            canvas.DrawLine(trunk, middle, x - Mark - 1, middle, line);
        }
        if (hasChildren)
        {
            canvas.DrawLine(x, middle + Mark + 1, x, bottom, line);
        }
        if (row.Status is { } status)
        {
            ReportPdf.Dot(canvas, x, middle, Mark, ReportPdf.Color(status));
        }
        else
        {
            using var ring = ReportPdf.Line(Connector, 0.8f);
            canvas.DrawCircle(x, middle, Mark - 0.4f, ring);
        }

        var baseline = middle + ReportPdf.Table.CapHalf;
        var textX = TextX(row);
        textX += Name(row).Draw(canvas, text.Name[0], textX, baseline);
        for (var i = 1; i < text.Name.Count; i++)
        {
            Name(row).Draw(canvas, text.Name[i], TextX(row), baseline + i * NoteLine);
        }
        foreach (var badge in Badges(row))
        {
            textX += 5;
            var width = BadgeText.Measure(badge) + 6;
            using var outline = ReportPdf.Line(Badge, 0.5f);
            canvas.DrawRoundRect(SKRect.Create(textX, middle - 4.5f, width, 9), 2, 2, outline);
            BadgeText.Draw(canvas, badge, textX + 3, middle + BadgeText.CapHalf);
            textX += width;
        }
        if (text.Notes.Length > 0)
        {
            Note.Draw(canvas, text.Notes, textX + 8, baseline);
        }
        for (var i = 0; i < text.Below.Count; i++)
        {
            Note.Draw(canvas, text.Below[i], TextX(row), baseline + (text.Name.Count + i) * NoteLine);
        }

        // The kind badge, filled grey as in the window, and the tier, left of the status word.
        if (row.Tier is { } tier)
        {
            var tierEnd = right - StatusWidth;
            var tierStart = tierEnd - Note.Draw(canvas, tier, tierEnd, baseline, Align.Right);
            if (row.Kind is { } kind)
            {
                var width = BadgeText.Measure(kind) + 6;
                var left = tierStart - 4 - width;
                using var fill = new SKPaint { Color = Badge, IsAntialias = true };
                canvas.DrawRoundRect(SKRect.Create(left, middle - 4.5f, width, 9), 2, 2, fill);
                KindText.Draw(canvas, kind, left + 3, middle + BadgeText.CapHalf);
            }
        }
        if (row.Status is { } word)
        {
            ReportPdf.Table.Draw(canvas, ReportPdf.Capitalized(StatusColors.Word(word)), right, baseline, Align.Right);
        }
    }
}
