using System.Globalization;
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
    private const float FitScale = 0.85f;

    // The tier ruler (the window's bar), seven columns, in the Tiers section under the tree: its numbers and the lines' icons above, a bar and dot per
    // row, and the philosophy's limit lines straight down the section under their numbers. The tree itself keeps its rows.
    private const float RulerColumn = 22;
    private const float RulerWidth = RulerColumn * 7;
    private const float RulerNumbers = 16;
    private const float RowIcon = 8;
    private const float RulerIcon = 6;
    private const float TierRow = 16;
    // The bar's weights follow the window's row, scaled to the page's smaller text (owner 2026-12-25: fine, not zoomed in).
    private const float BarWidth = 1.5f;
    private const float BarDot = 2.4f;
    private const float RingWidth = 0.9f;
    private const float HubDot = 0.65f;
    private const float HubDotPitch = 2.75f;
    private const float LimitDot = 0.8f;
    private const float LimitDotPitch = TierRow / 8;
    private static readonly TextStyle RulerText = new(ReportFace.Regular, 6.5f, ReportPdf.Muted);
    private static readonly SKColor Connector = SKColor.Parse(StatusColors.Trunk);
    private static readonly SKColor Badge = SKColor.Parse("#9A9A9A");
    private static readonly TextStyle BadgeText = new(ReportFace.Medium, 6.5f, ReportPdf.Muted, 0.2f);
    private static readonly TextStyle Note = ReportPdf.Table.With(ReportPdf.Muted);

    public static void Place(ReportLayout layout, IReadOnlyList<ReportRow> rows)
    {
        // The height a page holds below the heading, a little less, so rounding never pushes the last row over.
        var room = ReportLayout.Bottom - ReportLayout.Top - ReportPdf.HeadingHeight - 0.5f;
        // The space left on this page under the heading and the gap above it.
        var rest = ReportLayout.Bottom - layout.Y - 18 - ReportPdf.HeadingHeight - 0.5f;
        // Owner 2026-12-30: less gaps. The tree starts right here: whole, a little smaller when that is all it takes to
        // fit, else it carries on over the page. Only a tree longer than a page at 70% is written at 70%.
        var scale = Height(rows, 1) <= rest ? 1
            : Height(rows, FitScale) <= rest ? Math.Max(FitScale, rest / Height(rows, 1))
            : Height(rows, MinScale) > room ? MinScale
            : 1;
        // Drawn scaled about the left margin over a wider page, so the scaled tree still spans the text width.
        var right = Right(scale);
        // The heading keeps the first rows with it.
        ReportPdf.Heading(layout, Strings.ReportTree, Math.Min(Height(rows, scale), 8 * Row));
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
        return new(name, inline ? notes : "", [.. below.SelectMany(line => Note.Wrap(line, right - StatusWidth - 8 - TextX(row)))]);
    }

    // The centre of a row's mark at tree level <paramref name="level"/>.
    private static float MarkX(int level) => ReportLayout.Left + Mark + level * Step;

    private static float TextX(ReportRow row) => MarkX(row.Level) + 7;

    // Where the name, badges and notes end: the kind, the tier and the status word are right of it.
    private static float NameEnd(ReportRow row, float right) => right - StatusWidth - 8 - (TierWidth(row) is var tier and > 0 ? tier + 8 : 0);

    // The kind's icons and the tier, as at the right of the window's row.
    private static float TierWidth(ReportRow row) =>
        row.Tier is not { } tier ? 0 : Note.Measure(tier) + (row.Icons.Count > 0 ? IconsWidth(row) + 4 : 0);

    private static float IconsWidth(ReportRow row) => (row.Icons.Count * (RowIcon + 2)) - 2;

    // The window's own icon drawings, with their top left corner at (left, top).
    private static void DrawGlyph(SKCanvas canvas, KindGlyph glyph, SKColor colour, float left, float top, float size)
    {
        using var path = SKPath.ParseSvgPathData(KindGlyphs.Path(glyph));
        using var paint = ReportPdf.Line(colour, (float)KindGlyphs.Stroke);
        paint.StrokeCap = SKStrokeCap.Round;
        paint.StrokeJoin = SKStrokeJoin.Round;
        canvas.Save();
        canvas.Translate(left, top);
        canvas.Scale(size / (float)KindGlyphs.Grid);
        canvas.DrawPath(path, paint);
        canvas.Restore();
    }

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

        // The kind's icons and the tier, left of the status word.
        if (row.Tier is { } tier)
        {
            var tierEnd = right - StatusWidth - 8;
            var iconLeft = tierEnd - Note.Draw(canvas, tier, tierEnd, baseline, Align.Right) - 4 - IconsWidth(row);
            for (var i = 0; i < row.Icons.Count; i++)
            {
                DrawGlyph(canvas, row.Icons[i], ReportPdf.Muted, iconLeft + (i * (RowIcon + 2)), middle - (RowIcon / 2), RowIcon);
            }
        }
        if (row.Status is { } word)
        {
            ReportPdf.Table.Draw(canvas, ReportPdf.Capitalized(StatusColors.Word(word)), right, baseline, Align.Right);
        }
    }

    private static SKColor LimitColour(RulerLine line) =>
        line.Tag == null ? SKColor.Parse("#4B5160") : ReportPdf.Color(ConnectionStatus.Orange);

    // The middle of a tier's column, with the ruler's left edge at <paramref name="left"/>: a number, a dot and a limit line stand there.
    private static float RulerX(float left, double tier) => left + (float)(tier - 0.5) * RulerColumn;

    /// <summary>
    /// The Tiers section under the tree: one line per device with its name, its tier text ("Tier 3+1, 1 hub in front") and its
    /// bar on the 1 to 7 ruler, with the philosophy's limit lines running down it. The tree above is not changed.
    /// </summary>
    public static void PlaceTiers(ReportLayout layout, IReadOnlyList<ReportRow> rows)
    {
        var bars = rows.Where(row => row.BarTier != null && row.Tier != null).ToList();
        if (bars.Count == 0)
        {
            return;
        }
        var lines = bars[0].BarLines;
        var left = ReportLayout.Right - RulerWidth;
        // Under the numbers, each line's icons on its tier; the line carries on below them.
        var icons = lines.SelectMany(line => KindGlyphs.Marks(line.Tag).Select(glyph => (Tier: Math.Min(line.Tier, 7), Glyph: glyph, Line: line)))
            .GroupBy(icon => icon.Tier)
            .Select(column => column.DistinctBy(icon => icon.Glyph).OrderBy(icon => icon.Glyph == KindGlyph.Stop).ToList()).ToList();
        var head = RulerNumbers + (RulerIcon * Math.Max(1, icons.Select(column => column.Count).DefaultIfEmpty(0).Max()));
        ReportPdf.Heading(layout, Strings.ReportTiers, head + TierRow * Math.Min(bars.Count, 4));
        Action<SKCanvas, float> ruler = (canvas, top) =>
        {
            for (var tier = 1; tier <= 7; tier++)
            {
                RulerText.Draw(canvas, tier.ToString(CultureInfo.InvariantCulture), RulerX(left, tier), top + RulerNumbers - 5, Align.Center);
            }
            foreach (var column in icons)
            {
                var x = RulerX(left, column[0].Tier);
                for (var i = 0; i < column.Count; i++)
                {
                    DrawGlyph(canvas, column[i].Glyph, LimitColour(column[i].Line), x - (RulerIcon / 2), top + RulerNumbers - 3 + (i * RulerIcon), RulerIcon);
                }
                foreach (var line in lines.Where(line => Math.Min(line.Tier, 7) == column[0].Tier))
                {
                    DrawLimit(canvas, line, x, top + RulerNumbers - 3 + (column.Count * RulerIcon), top + head);
                }
            }
        };
        layout.Place(head, ruler);
        var tierRoom = bars.Max(row => Note.Measure(row.Tier!));
        var nameRoom = left - ReportLayout.Left - tierRoom - 16;
        foreach (var row in bars)
        {
            var name = ReportPdf.Table.Wrap(row.Text, nameRoom);
            var height = TierRow + ((name.Count - 1) * NoteLine);
            layout.Place(height, (canvas, top) =>
            {
                var middle = top + TierRow / 2;
                var baseline = middle + ReportPdf.Table.CapHalf;
                using var rule = ReportPdf.Line(ReportPdf.Rule, 0.4f);
                canvas.DrawLine(ReportLayout.Left, top, ReportLayout.Right, top, rule);
                for (var i = 0; i < name.Count; i++)
                {
                    ReportPdf.Table.Draw(canvas, ReportPdf.Table.Fit(name[i], nameRoom), ReportLayout.Left, baseline + (i * NoteLine));
                }
                Note.Draw(canvas, row.Tier ?? "", ReportLayout.Left + nameRoom + 8, baseline);
                DrawRuler(canvas, row, top, top + height, middle, left);
            }, () =>
            {
                layout.Place(14,
                    (canvas, top) => ReportPdf.Strong.With(ReportPdf.Muted).Draw(canvas, Strings.ReportTiers, ReportLayout.Left, top + 10));
                layout.Place(head, ruler);
            });
        }
    }

    private static void DrawLimit(SKCanvas canvas, RulerLine limit, float x, float top, float bottom)
    {
        using var paint = ReportPdf.Line(LimitColour(limit), LimitDot);
        paint.StrokeCap = SKStrokeCap.Round;
        // A whole number of dots to a row, so they carry on evenly into the next row.
        paint.PathEffect = SKPathEffect.CreateDash([0.01f, LimitDotPitch - 0.01f], 0);
        canvas.DrawLine(x, top, x, bottom, paint);
    }

    // One row's bar and dot, and the limit lines through the whole row so they run unbroken down the section.
    private static void DrawRuler(SKCanvas canvas, ReportRow row, float top, float bottom, float middle, float rulerLeft)
    {
        foreach (var limit in row.BarLines)
        {
            var x = RulerX(rulerLeft, Math.Min(limit.Tier, 7));
            DrawLimit(canvas, limit, x, top, bottom);
        }
        if (row.BarTier is not { } tier)
        {
            return;
        }
        var left = rulerLeft + 1;
        var end = rulerLeft + RulerWidth - 1;
        using var track = ReportPdf.Line(ReportPdf.Rule, BarWidth);
        track.StrokeCap = SKStrokeCap.Round;
        canvas.DrawLine(left, middle, end, middle, track);
        var colour = tier > 7 ? ReportPdf.Color(ConnectionStatus.Red) : row.BarColour is { } hex ? SKColor.Parse(hex) : ReportPdf.Accent;
        using var fill = ReportPdf.Line(colour, BarWidth);
        fill.StrokeCap = SKStrokeCap.Round;
        var at = RulerX(rulerLeft, Math.Clamp(tier, 1, 7));
        canvas.DrawLine(left, middle, at, middle, fill);
        ReportPdf.Dot(canvas, at, middle, BarDot, colour);
        // The computer's own hubs: the same line goes on from the real tier, dotted in another colour, ending in a ring.
        if (row.BarWithComputer is { } with && with > tier)
        {
            var teal = SKColor.Parse("#00A6C8");
            var to = RulerX(rulerLeft, Math.Clamp(with, 1, 7));
            for (var dot = at + BarDot + 1.5f; dot <= to - BarDot - 1.5f; dot += HubDotPitch)
            {
                ReportPdf.Dot(canvas, dot, middle, HubDot, teal);
            }
            using var ring = ReportPdf.Line(teal, RingWidth);
            canvas.DrawCircle(to, middle, BarDot - (RingWidth / 2), ring);
        }
    }
}
