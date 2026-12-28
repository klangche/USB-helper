using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.VisualTree;
using SkiaSharp;
using UsbHelper.App.Resources;
using UsbHelper.App.ViewModels;

namespace UsbHelper.App.Report;

/// <summary>
/// The USB standards page as an A4 PDF (owner 2026-12-27). It prints the page itself, laid out in the light look, so the two
/// never differ: text stays real text in Inter, cards and tables are vector, drawings are pictures and source links can be
/// clicked. It builds controls, so it runs on the UI thread.
/// </summary>
internal static class StandardsPdf
{
    // The width the page is laid out at, in pixels, and the space over and under it on a sheet, in points.
    private const double ViewWidth = 704;
    private const float Top = 40;
    private const float Bottom = 56;
    private const float KeepWithHeading = 90;

    private sealed record Item(float Top, float Bottom, Action<SKCanvas> Draw);

    public static byte[] Make(DateTime created)
    {
        var view = new StandardsView();
        view.Styles.Add(new StyleInclude(new Uri("avares://UsbHelper/")) { Source = new Uri("avares://UsbHelper/V2Theme.axaml") });
        // A window that is never shown: it gives the page the app's styles, always in the light theme.
        var host = new Window { Content = view, RequestedThemeVariant = ThemeVariant.Light };
        // The cards without their scroll viewer: a page that is never on screen has nothing to scroll.
        var sections = view.FindControl<StackPanel>("Sections")!;
        view.FindControl<ScrollViewer>("Scroll")!.Content = null;
        sections.Margin = default;
        var title = new TextBlock { Text = "USB standards", FontSize = 24, FontWeight = FontWeight.SemiBold };
        sections.Children.Insert(0, title);
        view.Content = sections;
        view.Measure(new Size(ViewWidth, double.PositiveInfinity));
        view.Arrange(new Rect(view.DesiredSize));
        view.UpdateLayout();
        var items = new List<Item>();
        var atoms = new List<(float Top, float Bottom)>();
        var pictures = new List<SKImage>();
        try
        {
            lock (ReportPdf.Gate)
            {
                Walk(sections, sections, 1, items, atoms, pictures);
                return Write(items, atoms, (float)sections.Bounds.Width, created);
            }
        }
        finally
        {
            pictures.ForEach(picture => picture.Dispose());
            host.Content = null;
            host.Close();
        }
    }

    private static void Walk(Visual visual, Visual root, double opacity, List<Item> items, List<(float, float)> atoms, List<SKImage> pictures)
    {
        if (!visual.IsVisible || visual.TransformToVisual(root) is not { } matrix)
        {
            return;
        }
        opacity *= visual.Opacity;
        var area = new Rect(visual.Bounds.Size).TransformToAABB(matrix);
        var rect = new SKRect((float)area.X, (float)area.Y, (float)area.Right, (float)area.Bottom);
        switch (visual)
        {
            case Viewbox:
                var picture = Picture(visual);
                if (picture != null)
                {
                    pictures.Add(picture);
                    items.Add(new(rect.Top, rect.Bottom, canvas => canvas.DrawImage(picture, rect, new SKSamplingOptions(SKCubicResampler.Mitchell))));
                    atoms.Add((rect.Top, rect.Bottom));
                }
                return;
            // A link inside the page has nowhere to go on paper.
            case HyperlinkButton { NavigateUri: null }:
                return;
            case HyperlinkButton link:
                var url = link.NavigateUri!.AbsoluteUri;
                items.Add(new(rect.Top, rect.Bottom, canvas => canvas.DrawUrlAnnotation(rect, url)));
                break;
            case Border border:
                Box(border, rect, opacity, items);
                if (border.Classes.Contains("standard"))
                {
                    // A card does not start at the very foot of a sheet with nothing in it yet.
                    atoms.Add((rect.Top, rect.Top + KeepWithHeading));
                }
                if (border.Classes.Contains("row") || border.Classes.Contains("part"))
                {
                    atoms.Add((rect.Top, rect.Bottom));
                }
                break;
            case TextBlock block:
                Text(block, rect, opacity, items, atoms);
                return;
        }
        foreach (var child in visual.GetVisualChildren())
        {
            Walk(child, root, opacity, items, atoms, pictures);
        }
    }

    private static SKImage? Picture(Visual drawing)
    {
        const double Scale = 2.5;
        var size = drawing.Bounds.Size;
        if (size.Width < 1 || size.Height < 1)
        {
            return null;
        }
        using var bitmap = new RenderTargetBitmap(
            new PixelSize((int)Math.Ceiling(size.Width * Scale), (int)Math.Ceiling(size.Height * Scale)), new Vector(96 * Scale, 96 * Scale));
        bitmap.Render(drawing);
        using var png = new MemoryStream();
        bitmap.Save(png, new PngBitmapEncoderOptions());
        return SKImage.FromEncodedData(png.ToArray());
    }

    private static SKColor? Colour(IBrush? brush, double opacity) => brush is ISolidColorBrush solid && solid.Color.A > 0
        ? new SKColor(solid.Color.R, solid.Color.G, solid.Color.B, (byte)Math.Round(solid.Color.A * opacity * solid.Opacity))
        : null;

    private static void Box(Border border, SKRect rect, double opacity, List<Item> items)
    {
        var fill = Colour(border.Background, opacity);
        var line = Colour(border.BorderBrush, opacity);
        var radius = (float)border.CornerRadius.TopLeft;
        var thickness = border.BorderThickness;
        if (fill == null && (line == null || thickness == default))
        {
            return;
        }
        items.Add(new(rect.Top, rect.Bottom, canvas =>
        {
            if (fill is { } colour)
            {
                using var paint = new SKPaint { Color = colour, IsAntialias = true };
                canvas.DrawRoundRect(rect, radius, radius, paint);
            }
            if (line is not { } edge || thickness == default)
            {
                return;
            }
            using var stroke = ReportPdf.Line(edge, 1);
            if (thickness.Left == 0 && thickness.Top == 0)
            {
                // A table row: only the line under it.
                canvas.DrawLine(rect.Left, rect.Bottom - 0.5f, rect.Right, rect.Bottom - 0.5f, stroke);
            }
            else
            {
                canvas.DrawRoundRect(rect, radius, radius, stroke);
            }
        }));
    }

    // Line by line as the page wrapped it, so the breaks are the same as on screen; a lead-in keeps its bold.
    private static void Text(TextBlock block, SKRect rect, double opacity, List<Item> items, List<(float, float)> atoms)
    {
        List<(string Text, FontWeight Weight)> runs = block.Inlines is { Count: > 0 } inlines
            ? inlines.OfType<Run>().Select(run => (run.Text ?? "", run.IsSet(TextElement.FontWeightProperty) ? run.FontWeight : block.FontWeight)).ToList()
            : [(block.Text ?? "", block.FontWeight)];
        var all = string.Concat(runs.Select(run => run.Text));
        if (all.Length == 0)
        {
            return;
        }
        var colour = Colour(block.Foreground, opacity) ?? ReportPdf.Ink;
        var size = (float)block.FontSize;
        var x = rect.Left + (float)block.Padding.Left;
        var y = rect.Top + (float)block.Padding.Top;
        foreach (var line in block.TextLayout.TextLines)
        {
            var from = Math.Min(line.FirstTextSourceIndex, all.Length);
            var to = Math.Min(from + line.Length, all.Length);
            var baseline = y + (float)line.Baseline;
            var left = x + (float)line.Start;
            var parts = new List<(string Text, TextStyle Style)>();
            var start = 0;
            foreach (var (text, weight) in runs)
            {
                var a = Math.Max(from, start);
                var b = Math.Min(to, start + text.Length);
                if (b > a)
                {
                    var face = weight >= FontWeight.SemiBold ? ReportFace.SemiBold : weight >= FontWeight.Medium ? ReportFace.Medium : ReportFace.Regular;
                    parts.Add((text[(a - start)..(b - start)].Replace("\r", "").Replace("\n", ""), new TextStyle(face, size, colour)));
                }
                start += text.Length;
            }
            var bottom = y + (float)line.Height;
            items.Add(new(y, bottom, canvas =>
            {
                var at = left;
                foreach (var (text, style) in parts)
                {
                    at += style.Draw(canvas, text, at, baseline);
                }
            }));
            // A section's title stays with what follows it.
            atoms.Add((y, block.Classes.Contains("title") ? bottom + KeepWithHeading : bottom));
            y = bottom;
        }
    }

    private static byte[] Write(List<Item> items, List<(float Top, float Bottom)> atoms, float width, DateTime created)
    {
        var scale = ReportLayout.Width / width;
        var height = (ReportLayout.PageHeight - Top - Bottom) / scale;
        // A sheet is added only for words, drawings or cards still to come, so a card's bottom edge never gets one of its own.
        var content = atoms.Count == 0 ? 0 : atoms.Max(atom => atom.Bottom);
        var end = items.Count == 0 ? 0 : items.Max(item => item.Bottom);

        // Where each sheet starts: a break never goes through a line, a drawing, a card or a table row that fits on a sheet.
        var starts = new List<float> { 0 };
        while (starts[^1] + height < content)
        {
            var from = starts[^1];
            var at = from + height;
            bool moved;
            do
            {
                moved = false;
                foreach (var (top, bottom) in atoms)
                {
                    if (top < at && bottom > at && top > from + 1)
                    {
                        at = top - 1;
                        moved = true;
                    }
                }
            }
            while (moved);
            starts.Add(at);
        }

        var version = AppVersion.Current;
        var metadata = SKDocumentPdfMetadata.Default;
        metadata.Title = "USB standards";
        metadata.Creator = string.Format(CultureInfo.InvariantCulture, Strings.ReportCreator, version);
        metadata.Creation = created;
        metadata.Modified = created;
        using var output = new MemoryStream();
        using (var document = SKDocument.CreatePdf(output, metadata))
        {
            for (var page = 0; page < starts.Count; page++)
            {
                var from = starts[page];
                var to = page + 1 < starts.Count ? starts[page + 1] : Math.Min(end, from + height);
                var canvas = document.BeginPage(ReportLayout.PageWidth, ReportLayout.PageHeight);
                canvas.Save();
                canvas.Translate(ReportLayout.Left, Top);
                canvas.Scale(scale);
                canvas.ClipRect(new SKRect(-2, 0, width + 2, to - from));
                canvas.Translate(0, -from);
                // Boxes run on over a break; a line of text belongs to one sheet only, so it is not copied twice.
                foreach (var item in items)
                {
                    if (item.Bottom > from && item.Top < to)
                    {
                        item.Draw(canvas);
                    }
                }
                canvas.Restore();
                var y = ReportLayout.PageHeight - ReportLayout.Mm(12);
                ReportPdf.Caption.Draw(canvas, "USB standards", ReportLayout.Left, y);
                ReportPdf.Caption.Draw(canvas, string.Format(CultureInfo.InvariantCulture, Strings.ReportGeneratedBy, version),
                    ReportLayout.PageWidth / 2, y, Align.Center);
                ReportPdf.Caption.Draw(canvas, string.Format(CultureInfo.InvariantCulture, Strings.ReportPage, page + 1, starts.Count),
                    ReportLayout.Right, y, Align.Right);
                document.EndPage();
            }
            document.Close();
        }
        return output.ToArray();
    }
}
