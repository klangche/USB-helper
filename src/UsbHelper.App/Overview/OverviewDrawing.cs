using System.Globalization;
using SkiaSharp;
using UsbHelper.App.Report;
using UsbHelper.App.Resources;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.Detection;
using UsbHelper.Core.Diagnostics;

namespace UsbHelper.App.Overview;

/// <summary>
/// Draws the visual overview (#694) with SkiaSharp, in one place so a PDF or an export can use it too: soft bands or rings
/// named "Tier 1", "Tier 2" and so on, curved lines from each box to its parent in the colour of the line's status, a card
/// per box with its status dot, and a note that the tiers count the computer's own hubs, which the tree's rows do not
/// (owner decision on #692). Sizes are in points; the caller scales the canvas.
/// </summary>
public static class OverviewDrawing
{
    private const float LabelRoom = 54;
    private const float CardHeight = 22;
    private const float MaxCardWidth = 168;
    private const float MinCardWidth = 54;
    // Top to bottom: the space between two boxes of a tier, a name's next line, and the most lines a name wraps to.
    private const float CardGap = 8;
    private const float LineStep = 9.5f;
    private const int MaxLines = 3;
    // The colours and text styles of the drawing in progress (#755): Draw sets them under the lock it holds, from the
    // palette it is given, so one drawing never sees another's.
    private static OverviewPalette palette = OverviewPalette.Light;
    private static SKColor Background => palette.Background;
    private static SKColor BandFill => palette.Band;
    private static SKColor CardBorder => palette.CardBorder;
    private static readonly SKColor Trunk = SKColor.Parse(StatusColors.Trunk);
    private static TextStyle TierLabel => new(ReportFace.SemiBold, 8, palette.Muted, 0.6f);
    // A philosophy's maximum tier (orange) and the tiers past it (red): a light tint of the status colours for the band,
    // the full colour for its name.
    internal static readonly SKColor AtMaxFill = OverviewPalette.Light.AtMaxFill;
    internal static readonly SKColor OverMaxFill = OverviewPalette.Light.OverMaxFill;
    private static readonly TextStyle TierLabelAtMax = new(ReportFace.SemiBold, 8, SKColor.Parse(StatusColors.Hex(ConnectionStatus.Orange)), 0.6f);
    private static readonly TextStyle TierLabelOverMax = new(ReportFace.SemiBold, 8, SKColor.Parse(StatusColors.Hex(ConnectionStatus.Red)), 0.6f);
    private static TextStyle CardText => new(ReportFace.Medium, 8.5f, palette.Ink);
    private static readonly TextStyle ComputerText = new(ReportFace.SemiBold, 9, SKColors.White);
    private static TextStyle BuiltInText => new(ReportFace.Regular, 8.5f, palette.Muted, Oblique: true);

    /// <summary>"Tier 3": the label of a tier's band or ring; the last band is "Tier 7+", which groups every tier past it.</summary>
    public static string TierName(int tier) => string.Format(CultureInfo.CurrentCulture,
        tier >= OverviewNode.ShownTiers ? Strings.OverviewTierPlus : Strings.OverviewTier, Math.Min(tier, OverviewNode.ShownTiers));

    /// <summary>
    /// Draws <paramref name="root"/> in <paramref name="kind"/> filling <paramref name="bounds"/>, on a white background, at
    /// <paramref name="fixedZoom"/> when given (the PDF's is fixed and small), else at <see cref="Zoom"/>, in <paramref name="colours"/> (light by default).
    /// </summary>
    public static void Draw(SKCanvas canvas, OverviewNode root, OverviewLayoutKind kind, SKRect bounds, float? fixedZoom = null, OverviewPalette? colours = null)
    {
        lock (ReportPdf.Gate) // The Inter faces are shared with the PDF (see ReportPdf).
        {
            palette = colours ?? OverviewPalette.Light;
            try
            {
                using var background = new SKPaint { Color = Background };
                canvas.DrawRect(bounds, background);
                // A small tree is drawn larger, cards, names and all, so it fills the space instead of sitting small in it.
                var zoom = fixedZoom ?? Zoom(root, kind, bounds.Size);
                canvas.Save();
                canvas.Translate(bounds.Left, bounds.Top);
                canvas.Scale(zoom);
                DrawAt(canvas, root, kind, SKRect.Create(bounds.Width / zoom, bounds.Height / zoom));
                canvas.Restore();
            }
            finally
            {
                palette = OverviewPalette.Light; // Helpers used outside a drawing, and the tests, see the light one.
            }
        }
    }

    /// <summary>The largest a tree is drawn: past it a tiny tree would get huge cards.</summary>
    public const float MaxZoom = 2.5f;

    /// <summary>
    /// How much larger than its own size the overview is drawn in <paramref name="size"/>: as much as the space allows
    /// along its tiers, from 1 up to <see cref="MaxZoom"/>. Its own size is a band of 56 points a tier (48 a ring in
    /// Circles, 150 a column left to right) for <see cref="OverviewNode.ShownTiers"/> tiers, so every tree is drawn at the
    /// same scale, whatever its depth or width.
    /// </summary>
    internal static float Zoom(OverviewNode root, OverviewLayoutKind kind, SKSize size)
    {
        const int tiers = OverviewNode.ShownTiers;
        var note = root.All().Any(node => node.Kind == OverviewNodeKind.BuiltInHub) ? 16 : 0;
        var circle = (((2 * tiers) + 1) * 48f) + 16;
        var zoom = kind switch
        {
            OverviewLayoutKind.LeftToRight => size.Width / ((tiers * 150f) + 16),
            OverviewLayoutKind.Circles => Math.Min(size.Width / circle, size.Height / (circle + note)),
            _ => size.Height / ((tiers * 56f) + 16 + note),
        };
        return Math.Clamp(zoom, 1, MaxZoom);
    }

    // The drawing at its own size in bounds; Draw scales it.
    private static void DrawAt(SKCanvas canvas, OverviewNode root, OverviewLayoutKind kind, SKRect bounds)
    {
        const int tiers = OverviewNode.ShownTiers;
        // The note gets a strip of its own at the bottom, so no card covers it.
        var note = root.All().Any(node => node.Kind == OverviewNodeKind.BuiltInHub);
        if (note)
        {
            TierLabel.Draw(canvas, Strings.OverviewBuiltInNote, bounds.Left + 10, bounds.Bottom - 6);
            bounds = bounds with { Bottom = bounds.Bottom - 16 };
        }
        var area = Area(bounds, kind);
        // Top to bottom: each box as wide as its name needs, the names wrapped onto up to three lines when the row is
        // too narrow for them on one; when even that is too wide, every box is narrowed alike and the names are cut.
        var (lines, widths) = kind == OverviewLayoutKind.TopToBottom ? Fitted(root, area.Width) : (1, null);
        var squeeze = 1f;
        if (widths != null)
        {
            OverviewLayout.Packed(root, node => widths[node] + CardGap, out var total);
            squeeze = Math.Min(1, area.Width / total);
        }
        var points = OverviewLayout.Place(root, kind, area, widths == null ? null : node => widths[node] + CardGap);
        var cardWidth = widths == null ? CardWidth(root, kind, area, points) : 0;
        Tiers(canvas, kind, bounds, area, tiers, root.MaxTier, root.DeepestTier > tiers);
        foreach (var parent in root.All())
        {
            foreach (var child in parent.Children)
            {
                Edge(canvas, kind, area, points[parent], points[child], child);
            }
        }
        foreach (var node in root.All())
        {
            // In Circles a box lies along its ring, so it stays inside its band; never upside down.
            var turn = kind == OverviewLayoutKind.Circles && node.Kind != OverviewNodeKind.Computer
                ? Upright(MathF.Atan2(points[node].Y - area.MidY, points[node].X - area.MidX) * 180 / MathF.PI + 90)
                : 0;
            canvas.Save();
            canvas.RotateDegrees(turn, points[node].X, points[node].Y);
            // The computer's box stays inside the tier 1 disc in Circles.
            var widest = kind == OverviewLayoutKind.Circles && node.Kind == OverviewNodeKind.Computer ? Chord(area, 1, tiers) : float.MaxValue;
            var width = widths == null ? BoxWidth(node, kind, area, tiers, cardWidth) : widths[node] * squeeze;
            Card(canvas, node, points[node], width, widest, lines);
            canvas.Restore();
        }
    }

    /// <summary>
    /// How wide <paramref name="node"/>'s box is: <paramref name="cardWidth"/>, but in Circles only as wide as its name
    /// needs and never wider than its band allows (the name is shortened instead).
    /// </summary>
    internal static float BoxWidth(OverviewNode node, OverviewLayoutKind kind, SKRect area, int tiers, float cardWidth)
    {
        if (kind != OverviewLayoutKind.Circles || node.Kind == OverviewNodeKind.Computer)
        {
            return cardWidth;
        }
        var chord = Chord(area, Math.Min(node.Tier, tiers), tiers);
        var wanted = Math.Max(Style(node).Measure(node.Name) + Padding(node), MinCardWidth);
        return Math.Min(Math.Min(cardWidth, wanted), chord);
    }

    // The fewest lines, one to three, at which every name fits its box and the boxes fit side by side in
    // <paramref name="room"/>, with each box's width at that many lines; three when nothing fits.
    private static (int Lines, Dictionary<OverviewNode, float> Widths) Fitted(OverviewNode root, float room)
    {
        Dictionary<OverviewNode, float> widths = [];
        for (var lines = 1; lines <= MaxLines; lines++)
        {
            widths = root.All().ToDictionary(node => node, node => Wanted(node, lines));
            OverviewLayout.Packed(root, node => widths[node] + CardGap, out var total);
            if (total <= room)
            {
                return (lines, widths);
            }
        }
        return (MaxLines, widths);
    }

    // How wide a box must be for its name on at most <paramref name="lines"/> lines (the computer's on one).
    internal static float Wanted(OverviewNode node, int lines)
    {
        var style = Style(node);
        if (node.Kind == OverviewNodeKind.Computer)
        {
            return Math.Clamp(style.Measure(node.Name) + 24, MinCardWidth, MaxCardWidth + 40);
        }
        var text = TextWidth(style, node.Name, lines);
        return Math.Clamp(text + Padding(node), MinCardWidth, MaxCardWidth);
    }

    // The room a box takes besides its name: the margins, and the status dot.
    private static float Padding(OverviewNode node) => (node.Status == null ? 20 : 28) + Marks(node);

    // The room of the icons at a box's right end (#755): the camera and the speaker, then the warning.
    private static float Marks(OverviewNode node) => (node.Media switch { UsbDeviceKind.CameraAndAudio => 2 * MarkWidth, null => 0, _ => MarkWidth }) + (node.Warnings.Count > 0 ? MarkWidth : 0);

    private const float MarkWidth = 13;

    // The narrowest width at which <paramref name="text"/> wraps at spaces onto at most <paramref name="lines"/> lines.
    private static float TextWidth(TextStyle style, string text, int lines)
    {
        var low = text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(style.Measure).DefaultIfEmpty(0).Max();
        var high = style.Measure(text);
        for (var i = 0; i < 12 && high - low > 0.5f; i++)
        {
            var middle = (low + high) / 2;
            (style.Wrap(text, middle).Count <= lines ? ref high : ref low) = middle;
        }
        return style.Wrap(text, high).Max(style.Measure);
    }

    // The widest straight box that stays inside its tier's band in Circles: its outer corners reach the band's edge.
    // Internal for the tests.
    internal static float Chord(SKRect area, int tier, int tiers)
    {
        var edge = OverviewLayout.RingEdge(area, tier, tiers) - 2;
        var outside = OverviewLayout.Ring(area, tier, tiers) + CardHeight / 2;
        return 2 * MathF.Sqrt(Math.Max(0, (edge * edge) - (outside * outside)));
    }

    private static TextStyle Style(OverviewNode node) => node.Kind switch
    {
        OverviewNodeKind.Computer => ComputerText,
        OverviewNodeKind.BuiltInHub => BuiltInText,
        _ => CardText,
    };

    // An angle in degrees turned into (-90, 90], so text drawn at it reads left to right.
    private static float Upright(float degrees)
    {
        degrees = ((degrees % 360) + 360) % 360;
        return degrees > 270 ? degrees - 360 : degrees > 90 ? degrees - 180 : degrees;
    }

    // Where the boxes go: room for the tier names, and half a card at each edge so no card is cut.
    private static SKRect Area(SKRect bounds, OverviewLayoutKind kind) => kind switch
    {
        OverviewLayoutKind.LeftToRight => new(bounds.Left + MaxCardWidth / 2 + 8, bounds.Top + 24 + CardHeight, bounds.Right - MaxCardWidth / 2 - 8, bounds.Bottom - CardHeight),
        OverviewLayoutKind.Circles => new(bounds.Left + 8, bounds.Top + 8, bounds.Right - 8, bounds.Bottom - 8),
        _ => new(bounds.Left + LabelRoom + 8, bounds.Top + 4, bounds.Right - 8, bounds.Bottom - 4),
    };

    // As wide as the name needs, at most as wide as the space between neighbours on one tier allows.
    private static float CardWidth(OverviewNode root, OverviewLayoutKind kind, SKRect area, IReadOnlyDictionary<OverviewNode, SKPoint> points)
    {
        if (kind is OverviewLayoutKind.LeftToRight)
        {
            return Math.Clamp(area.Width / OverviewNode.ShownTiers - 16, MinCardWidth, MaxCardWidth);
        }
        // Neighbours on a tier: in order along the row, or round the ring for Circles.
        Func<SKPoint, float> order = kind == OverviewLayoutKind.Circles ? point => MathF.Atan2(point.Y - area.MidY, point.X - area.MidX) : point => point.X;
        var gap = root.All().GroupBy(node => node.Tier)
            .Select(row => row.Select(node => points[node]).OrderBy(order).ToList())
            .SelectMany(row => kind == OverviewLayoutKind.Circles
                ? row.Zip(row.Skip(1).Append(row[0]), SKPoint.Distance).Where(gap => gap > 0) // Round the ring: the last box meets the first.
                : row.Zip(row.Skip(1), (a, b) => b.X - a.X))
            .DefaultIfEmpty(MaxCardWidth + 10).Min();
        return Math.Clamp(gap - 10, MinCardWidth, MaxCardWidth);
    }

    /// <summary>
    /// The colour of tier <paramref name="tier"/>'s band: orange at the philosophy's maximum, red past it, else
    /// <paramref name="plain"/>.
    /// </summary>
    internal static SKColor BandColor(int tier, long? maxTier, SKColor plain) =>
        maxTier is not { } max ? plain : tier == max ? palette.AtMaxFill : tier > max ? palette.OverMaxFill : plain;

    // The tier's name in the colour of its limit: orange at the maximum, red past it.
    private static TextStyle LabelStyle(int tier, long? maxTier) =>
        maxTier is not { } max ? TierLabel : tier == max ? TierLabelAtMax : tier > max ? TierLabelOverMax : TierLabel;

    // The tiers: alternate bands with their names, straight for the tree layouts, ring-shaped for Circles. With a
    // philosophy's maximum tier, that tier's band is orange and every band past it red, whether it holds a box or not.
    // With boxes past tier 7, the last band is the death zone: red with fine hatching, named so.
    private static void Tiers(SKCanvas canvas, OverviewLayoutKind kind, SKRect bounds, SKRect area, int tiers, long? maxTier, bool deathZone)
    {
        for (var tier = 1; tier <= tiers; tier++)
        {
            var zone = deathZone && tier == tiers;
            var limited = zone || (maxTier is { } max && tier >= max);
            using var fill = new SKPaint { Color = zone ? palette.OverMaxFill : BandColor(tier, maxTier, BandFill), IsAntialias = true };
            var label = zone ? TierLabelOverMax : LabelStyle(tier, maxTier);
            var name = (zone ? $"{TierName(tier)} · {Strings.OverviewDeathZone}" : TierName(tier)).ToUpperInvariant();
            switch (kind)
            {
                case OverviewLayoutKind.LeftToRight:
                    {
                        var width = area.Width / tiers;
                        var left = area.Left + (tier - 1) * width;
                        var rect = SKRect.Create(left + 2, bounds.Top + 2, width - 4, bounds.Height - 4);
                        if (tier % 2 == 1 || limited)
                        {
                            canvas.DrawRoundRect(rect, 8, 8, fill);
                        }
                        if (zone)
                        {
                            Hatch(canvas, rect);
                        }
                        label.Draw(canvas, name, left + width / 2, bounds.Top + 16, Align.Center);
                        break;
                    }
                case OverviewLayoutKind.Circles:
                    {
                        // From the outside in, so each band covers the inner part of the one outside it.
                        var outer = tiers + 1 - tier;
                        var outerZone = deathZone && outer == tiers;
                        var edge = OverviewLayout.RingEdge(area, outer, tiers);
                        using var band = new SKPaint
                        {
                            Color = outerZone ? palette.OverMaxFill : BandColor(outer, maxTier, outer % 2 == 1 ? BandFill : Background),
                            IsAntialias = true,
                        };
                        canvas.DrawCircle(area.MidX, area.MidY, edge, band);
                        if (outerZone)
                        {
                            // Hatched only in the ring itself: the bands inside are drawn over it next.
                            canvas.Save();
                            using var disc = new SKPath();
                            disc.AddCircle(area.MidX, area.MidY, edge);
                            canvas.ClipPath(disc, antialias: true);
                            Hatch(canvas, SKRect.Create(area.MidX - edge, area.MidY - edge, edge * 2, edge * 2));
                            canvas.Restore();
                        }
                        using var dash = SKPathEffect.CreateDash([3, 3], 0);
                        using var ring = new SKPaint
                        {
                            Color = CardBorder,
                            IsAntialias = true,
                            Style = SKPaintStyle.Stroke,
                            StrokeWidth = 0.8f,
                            PathEffect = dash,
                        };
                        canvas.DrawCircle(area.MidX, area.MidY, edge, ring);
                        // The name inside the top of the band, outside its boxes' ring: clear of them while the band is at
                        // least 44 points wide (the window's is for up to six tiers); in a narrower band a box at the very top
                        // can touch it.
                        (outerZone ? TierLabelOverMax : LabelStyle(outer, maxTier)).Draw(canvas,
                            (outerZone ? $"{TierName(outer)} · {Strings.OverviewDeathZone}" : TierName(outer)).ToUpperInvariant(),
                            area.MidX, area.MidY - edge + 11, Align.Center);
                        break;
                    }
                default:
                    {
                        var height = area.Height / tiers;
                        var top = area.Top + (tier - 1) * height;
                        var rect = SKRect.Create(bounds.Left + 2, top + 1, bounds.Width - 4, height - 2);
                        if (tier % 2 == 1 || limited)
                        {
                            canvas.DrawRoundRect(rect, 8, 8, fill);
                        }
                        if (zone)
                        {
                            Hatch(canvas, rect);
                        }
                        // The death zone's name goes on two lines in the narrow room beside the band.
                        if (zone)
                        {
                            label.Draw(canvas, TierName(tier).ToUpperInvariant(), bounds.Left + 12, top + height / 2 - 2);
                            label.Draw(canvas, Strings.OverviewDeathZone.ToUpperInvariant(), bounds.Left + 12, top + height / 2 + 8);
                        }
                        else
                        {
                            label.Draw(canvas, name, bounds.Left + 12, top + height / 2 + label.CapHalf);
                        }
                        break;
                    }
            }
        }
    }

    // Fine diagonal lines in the death zone's red over its band, inside its rounded corners.
    private static void Hatch(SKCanvas canvas, SKRect rect)
    {
        canvas.Save();
        using var clip = new SKPath();
        clip.AddRoundRect(rect, 8, 8);
        canvas.ClipPath(clip, antialias: true);
        using var line = new SKPaint
        {
            Color = SKColor.Parse(StatusColors.Hex(ConnectionStatus.Red)).WithAlpha(40),
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 1,
        };
        for (var x = rect.Left - rect.Height; x < rect.Right; x += 7)
        {
            canvas.DrawLine(x, rect.Bottom, x + rect.Height, rect.Top, line);
        }
        canvas.Restore();
    }

    // A line from the parent to the child: an S-curve along the tiers, in Circles round the ring inside the child's band.
    private static void Edge(SKCanvas canvas, OverviewLayoutKind kind, SKRect area, SKPoint from, SKPoint to, OverviewNode child)
    {
        using var paint = new SKPaint
        {
            Color = child.Status is { } status ? ReportPdf.Color(status).WithAlpha(150) : Trunk,
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 1.6f,
            StrokeCap = SKStrokeCap.Round,
            StrokeJoin = SKStrokeJoin.Round,
        };
        using var path = new SKPath();
        path.MoveTo(from);
        switch (kind)
        {
            case OverviewLayoutKind.Circles:
                {
                    // Out from the parent, round the ring inside the child's band, just inside its boxes, then out into
                    // the child: sampled in polar coordinates, with the turns eased so the corners are round.
                    var centre = new SKPoint(area.MidX, area.MidY);
                    var (r1, r2) = (SKPoint.Distance(from, centre), SKPoint.Distance(to, centre));
                    var a2 = MathF.Atan2(to.Y - centre.Y, to.X - centre.X);
                    var a1 = r1 < 0.5f ? a2 : MathF.Atan2(from.Y - centre.Y, from.X - centre.X);
                    var turn = MathF.IEEERemainder(a2 - a1, 2 * MathF.PI);
                    // Half way between the band's inner edge and the inner side of its boxes (a box is 22 high).
                    var arc = r2 - (r2 / child.Tier / 4) - (CardHeight / 4);
                    static float Ease(float t)
                    {
                        var c = Math.Clamp(t, 0, 1);
                        return c * c * (3 - (2 * c));
                    }
                    const int Steps = 64;
                    for (var i = 1; i <= Steps; i++)
                    {
                        var u = (float)i / Steps;
                        var radius = u < 0.5f ? r1 + ((arc - r1) * Ease(u / 0.25f)) : arc + ((r2 - arc) * Ease((u - 0.75f) / 0.25f));
                        var angle = a1 + (turn * Ease((u - 0.2f) / 0.6f));
                        path.LineTo(centre.X + (radius * MathF.Cos(angle)), centre.Y + (radius * MathF.Sin(angle)));
                    }
                    break;
                }
            case OverviewLayoutKind.LeftToRight:
                var midX = (from.X + to.X) / 2;
                path.CubicTo(midX, from.Y, midX, to.Y, to.X, to.Y);
                break;
            default:
                var midY = (from.Y + to.Y) / 2;
                path.CubicTo(from.X, midY, to.X, midY, to.X, to.Y);
                break;
        }
        canvas.DrawPath(path, paint);
    }

    // A rounded card: the computer filled dark, its own hubs dashed and quiet, hubs and devices white with a status dot.
    // The name wraps onto up to <paramref name="maxLines"/> lines, the card as tall as they need; what is left is cut.
    private static void Card(SKCanvas canvas, OverviewNode node, SKPoint centre, float width, float widest = float.MaxValue, int maxLines = 1)
    {
        var style = Style(node);
        if (node.Kind == OverviewNodeKind.Computer)
        {
            width = Math.Min(Math.Clamp(style.Measure(node.Name) + 24, width, MaxCardWidth + 40), widest);
            maxLines = 1;
        }
        var left = centre.X - width / 2;
        var textLeft = left + (node.Status == null ? 9 : 18);
        var room = left + width - 7 - Marks(node) - textLeft;
        var lines = Lines(style, node.Name, room, maxLines);
        var height = CardHeight + (lines.Count - 1) * LineStep;
        var rect = SKRect.Create(left, centre.Y - height / 2, width, height);
        using var blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 2);
        using var shadow = new SKPaint { Color = new SKColor(0, 0, 0, palette.Shadow), IsAntialias = true, MaskFilter = blur };
        canvas.DrawRoundRect(rect with { Top = rect.Top + 1.5f, Bottom = rect.Bottom + 1.5f }, 7, 7, shadow);
        using var fill = new SKPaint { Color = node.Kind == OverviewNodeKind.Computer ? palette.Accent : palette.CardFill, IsAntialias = true };
        canvas.DrawRoundRect(rect, 7, 7, fill);
        if (node.Kind != OverviewNodeKind.Computer)
        {
            using var dash = node.Kind == OverviewNodeKind.BuiltInHub ? SKPathEffect.CreateDash([3, 2], 0) : null;
            using var border = new SKPaint
            {
                Color = node.Warnings.Count > 0 ? SKColor.Parse(StatusColors.Hex(ConnectionStatus.Orange)) : node.Kind == OverviewNodeKind.Hub ? palette.Muted : CardBorder,
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = node.Warnings.Count > 0 ? 1.4f : node.Kind == OverviewNodeKind.Hub ? 1 : 0.8f,
                PathEffect = dash,
            };
            canvas.DrawRoundRect(rect, 7, 7, border);
        }
        if (node.Status is { } status)
        {
            ReportPdf.Dot(canvas, rect.Left + 10, centre.Y, 3.2f, ReportPdf.Color(status));
        }
        Icons(canvas, node, rect.Right - 7, centre.Y);
        var baseline = centre.Y + style.CapHalf - (lines.Count - 1) * LineStep / 2;
        foreach (var line in lines)
        {
            if (node.Status == null)
            {
                style.Draw(canvas, line, centre.X, baseline, Align.Center);
            }
            else
            {
                style.Draw(canvas, line, textLeft, baseline);
            }
            baseline += LineStep;
        }
    }

    // The icons at a box's right end (#755), drawn right to left from <paramref name="right"/>: an orange warning triangle,
    // then the speaker and the camera of an audio, camera or multimedia device (both), in the text's colour.
    private static void Icons(SKCanvas canvas, OverviewNode node, float right, float y)
    {
        if (node.Warnings.Count > 0)
        {
            right -= MarkWidth;
            var orange = node.AtLimitOnly ? SKColor.Parse("#F2B01E") : SKColor.Parse(StatusColors.Hex(ConnectionStatus.Orange));
            using var fill = new SKPaint { Color = orange, IsAntialias = true, StrokeJoin = SKStrokeJoin.Round, StrokeWidth = 1.4f };
            using var triangle = new SKPath();
            triangle.MoveTo(right + 5.5f, y - 5);
            triangle.LineTo(right + 11, y + 4.5f);
            triangle.LineTo(right, y + 4.5f);
            triangle.Close();
            canvas.DrawPath(triangle, fill);
            using var bar = new SKPaint { Color = palette.CardFill, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.2f, StrokeCap = SKStrokeCap.Round };
            canvas.DrawLine(right + 5.5f, y - 1.6f, right + 5.5f, y + 1.2f, bar);
            canvas.DrawPoint(right + 5.5f, y + 3, bar);
        }
        using var ink = new SKPaint { Color = palette.Muted, IsAntialias = true };
        using var line = new SKPaint { Color = palette.Muted, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1, StrokeCap = SKStrokeCap.Round };
        if (node.Media is UsbDeviceKind.Audio or UsbDeviceKind.CameraAndAudio)
        {
            right -= MarkWidth;
            using var speaker = new SKPath();
            speaker.MoveTo(right, y - 1.8f);
            speaker.LineTo(right + 2.6f, y - 1.8f);
            speaker.LineTo(right + 5.8f, y - 4.2f);
            speaker.LineTo(right + 5.8f, y + 4.2f);
            speaker.LineTo(right + 2.6f, y + 1.8f);
            speaker.LineTo(right, y + 1.8f);
            speaker.Close();
            canvas.DrawPath(speaker, ink);
            canvas.DrawArc(SKRect.Create(right + 3.4f, y - 3, 6, 6), -50, 100, false, line);
        }
        if (node.Media is UsbDeviceKind.Camera or UsbDeviceKind.CameraAndAudio)
        {
            right -= MarkWidth;
            canvas.DrawRoundRect(SKRect.Create(right, y - 3.6f, 8, 7.2f), 1.5f, 1.5f, ink);
            using var lens = new SKPath();
            lens.MoveTo(right + 8.6f, y - 0.9f);
            lens.LineTo(right + 11.4f, y - 2.8f);
            lens.LineTo(right + 11.4f, y + 2.8f);
            lens.LineTo(right + 8.6f, y + 0.9f);
            lens.Close();
            canvas.DrawPath(lens, ink);
        }
    }

    // The name in lines no wider than <paramref name="room"/>, at most <paramref name="maxLines"/>: the last one takes the
    // rest, cut with an ellipsis when it does not fit, as is a single word too long for a line.
    internal static IReadOnlyList<string> Lines(TextStyle style, string name, float room, int maxLines)
    {
        IReadOnlyList<string> wrapped = maxLines == 1 ? [name] : style.Wrap(name, room);
        var lines = wrapped.Take(maxLines - 1).Append(string.Join(' ', wrapped.Skip(maxLines - 1))).Where(line => line.Length > 0).DefaultIfEmpty("");
        return [.. lines.Select(line => style.Fit(line, room))];
    }

    /// <summary>The overview as a PNG of <paramref name="width"/> by <paramref name="height"/> points, at <paramref name="scale"/> pixels a point.</summary>
    public static byte[] Png(OverviewNode root, OverviewLayoutKind kind, float width, float height, float scale)
    {
        using var bitmap = new SKBitmap((int)Math.Ceiling(width * scale), (int)Math.Ceiling(height * scale));
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Scale(scale);
            Draw(canvas, root, kind, SKRect.Create(width, height));
        }
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}
