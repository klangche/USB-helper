using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.VisualTree;
using UsbHelper.App.Standards;

namespace UsbHelper.App;

/// <summary>
/// The USB standards page (owner 2026-12-27), built from <see cref="StandardsContent"/>: no text of the page is written here,
/// only how it is drawn.
/// </summary>
public partial class StandardsView : UserControl
{
    // What a contact carries. The colours are information, like the status colours, and are the same in every theme.
    private static readonly IBrush Power = Brush.Parse("#E5484D");
    private static readonly IBrush Ground = Brush.Parse("#4A4F58");
    private static readonly IBrush Setup = Brush.Parse("#A86400");
    private static readonly IBrush Usb2 = Brush.Parse("#0062CC");
    private static readonly IBrush Fast = Brush.Parse("#0E7C66");
    private static readonly IBrush Extra = Brush.Parse("#8E4EC6");
    private static readonly IBrush Empty = Brush.Parse("#2C3038");
    private static readonly IBrush Metal = Brush.Parse("#B9C0C9");
    private static readonly IBrush Cavity = Brush.Parse("#1B1E24");
    private static readonly IBrush Gold = Brush.Parse("#E7C873");
    private static readonly IBrush Router = Brush.Parse("#A85800");

    private static readonly (string Pin, string Name)[] Top =
        [("A12", "GND"), ("A11", "RX+"), ("A10", "RX−"), ("A9", "V+"), ("A8", "SBU"), ("A7", "D−"), ("A6", "D+"), ("A5", "CC"), ("A4", "V+"), ("A3", "TX−"), ("A2", "TX+"), ("A1", "GND")];

    private static readonly (string Pin, string Name)[] Bottom =
        [("B1", "GND"), ("B2", "TX+"), ("B3", "TX−"), ("B4", "V+"), ("B5", "VCONN"), ("B6", "D+"), ("B7", "D−"), ("B8", "SBU"), ("B9", "V+"), ("B10", "RX−"), ("B11", "RX+"), ("B12", "GND")];

    private CancellationTokenSource? gliding;

    private StandardsContent content = StandardsContent.Current;
    private readonly Dictionary<string, Border> cards = [];

    public StandardsView()
    {
        InitializeComponent();
        Build();
        Scroll.ScrollChanged += (_, _) => ShowCurrent();
        // What the keyboard reaches is scrolled in below the field, not into the fade.
        Sections.AddHandler(RequestBringIntoViewEvent, (_, e) => e.TargetRect = e.TargetRect.Inflate(new Thickness(0, 76, 0, 0)));
        ShowCurrent();
        Query.TextChanged += (_, _) =>
        {
            Clear.IsVisible = !string.IsNullOrEmpty(Query.Text);
            ShowHits(Query.Text ?? "");
            ShowResults();
        };
        // Also on a press: after a choice the field keeps the focus. Not when focus only reaches the clear button.
        Query.GotFocus += (_, e) =>
        {
            if (e.Source == Query)
            {
                ShowResults();
            }
        };
        Query.AddHandler(PointerPressedEvent, (_, _) => ShowResults(), Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        Query.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                ClearSearch(null, e);
            }
            else if (e.Key == Key.Enter && Hits.Children.FirstOrDefault() is Button first)
            {
                e.Handled = true;
                first.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            }
        };
        // A press on the page puts the results away; the words stay in the field.
        Scroll.AddHandler(PointerPressedEvent, (_, _) => Results.IsVisible = false, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    private void ShowResults() => Results.IsVisible = !string.IsNullOrWhiteSpace(Query.Text);

    private void ClearSearch(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        Query.Text = "";
        Query.Focus();
    }

    private void Build()
    {
        foreach (var section in content.Sections)
        {
            cards[section.Name] = Section(section.Group, section.Name, section.Title, section.Sources, [.. section.Blocks.Select(Block)]);
        }
    }

    // A newer page was downloaded (owner 2026-12-27): it takes the old one's place at the same scroll position, fading in.
    private void Refill()
    {
        if (content == StandardsContent.Current)
        {
            return;
        }
        content = StandardsContent.Current;
        var at = Scroll.Offset;
        Popup.Hide();
        ((StackPanel)((Flyout)Popup).Content!).Children.Clear();
        groups.Clear();
        sections.Clear();
        cards.Clear();
        Sections.Children.Clear();
        Build();
        UpdateLayout(); // the new cards have their places before the button names one
        Scroll.Offset = at;
        ShowCurrent();
        ShowHits(Query.Text ?? ""); // the old rows led to the old cards
        if (!MotionPolicy.Reduced)
        {
            _ = new Animation
            {
                Duration = TimeSpan.FromSeconds(0.25 * MotionPolicy.Slowdown),
                Children =
                {
                    new KeyFrame { Cue = new Cue(0), Setters = { new Setter(OpacityProperty, 0.2) } },
                    new KeyFrame { Cue = new Cue(1), Setters = { new Setter(OpacityProperty, 1.0) } },
                },
            }.RunAsync(Sections);
        }
    }

    private void OnNewPage()
    {
        if (CheckAccess()) // the app has one UI thread; each headless test has its own
        {
            Refill();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        StandardsContent.Changed += OnNewPage;
        Refill(); // one that arrived while another page was open
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        StandardsContent.Changed -= OnNewPage;
        base.OnDetachedFromVisualTree(e);
    }

    // The cards in page order, each with its button in the "Go to section" popup.
    private readonly List<(Border Card, string Name, RadioButton Button)> sections = [];

    /// <summary>One card, with its button in its group in the popup.</summary>
    private Border Section(string group, string jump, string title, IReadOnlyList<(string Text, Uri Url)> sources, IEnumerable<Control> body)
    {
        var stack = new StackPanel { Spacing = 8 };
        // The headline says where in "Go to section" this is (owner 2026-12-27).
        var where = Text(group == jump ? group : $"{group} · {jump}", "head");
        where.Classes.Add("where");
        stack.Children.Add(where);
        stack.Children.Add(Text(title, "title"));
        stack.Children.AddRange(body);
        var from = new WrapPanel();
        from.Children.Add(new TextBlock { Text = "Source:", FontSize = 12, Opacity = 0.6, VerticalAlignment = VerticalAlignment.Center });
        foreach (var (text, url) in sources)
        {
            from.Children.Add(new HyperlinkButton { Content = text, NavigateUri = url, FontSize = 12, Padding = new Thickness(8, 0, 0, 0) });
        }
        stack.Children.Add(from);
        var card = new Border { Child = stack };
        card.Classes.Add("standard");
        Sections.Children.Add(card);
        // No GroupName: Avalonia keeps named groups of controls outside a window in one list for all threads.
        var button = new RadioButton { Content = jump, Margin = new Thickness(0, 0, 8, 6) };
        button.Classes.Add("chip");
        button.Click += (_, _) =>
        {
            Popup.Hide();
            Glide(card);
        };
        Choices(group).Children.Add(button);
        sections.Add((card, jump, button));
        return card;
    }

    private FlyoutBase Popup => (FlyoutBase)Resources["SectionsFlyout"]!;

    private readonly Dictionary<string, WrapPanel> groups = [];

    // A group's heading and its buttons, made at its first section.
    private WrapPanel Choices(string group)
    {
        if (!groups.TryGetValue(group, out var choices))
        {
            var box = (StackPanel)((Flyout)Popup).Content!;
            box.Children.Add(Text(group, "head"));
            box.Children.Add(choices = groups[group] = new WrapPanel());
        }
        return choices;
    }

    private void OpenSections(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        Results.IsVisible = false;
        Popup.ShowAt(Scroll);
    }

    // The button names the section at the top of the page, and its choice is the raised one.
    private void ShowCurrent()
    {
        if (sections.Count == 0)
        {
            return;
        }
        var atEnd = Scroll.Offset.Y > 0 && Scroll.Offset.Y >= Scroll.Extent.Height - Scroll.Viewport.Height - 1;
        var current = atEnd
            ? sections[^1]
            : sections.LastOrDefault(each => (each.Card.TranslatePoint(default, Sections)?.Y ?? 0) <= Scroll.Offset.Y + 40, sections[0]);
        GoTo.Content = current.Name;
        // Each group's buttons are alone in their panel, so the others are cleared here.
        foreach (var each in sections)
        {
            each.Button.IsChecked = each.Button == current.Button;
        }
    }

    /// <summary>Lists what <paramref name="query"/> finds; a choice scrolls to it.</summary>
    internal void ShowHits(string query)
    {
        Hits.Children.Clear();
        ((ScrollViewer)Results.Child!).Offset = default; // new words, best first: not where the last list was scrolled to
        var texts = sections.Select(each => Passages(each.Card).ToList()).ToList();
        var hits = StandardsSearch.Find([.. texts.Select(passages => (IReadOnlyList<string>)[.. passages.Select(passage => passage.Text)])], query);
        foreach (var hit in hits)
        {
            var (block, text) = texts[hit.Section][hit.Passage];
            var row = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Content = new StackPanel
                {
                    Children =
                    {
                        new TextBlock { Text = sections[hit.Section].Name, FontWeight = FontWeight.SemiBold },
                        new TextBlock { Text = text, FontSize = 12, Opacity = 0.7, MaxLines = 2, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis },
                    },
                },
            };
            row.Click += (_, _) =>
            {
                Results.IsVisible = false;
                Glide(block, above: 48);
            };
            Hits.Children.Add(row);
        }
        if (hits.Count == 0 && !string.IsNullOrWhiteSpace(query))
        {
            Hits.Children.Add(new TextBlock { Text = "Nothing found", Opacity = 0.7 });
        }
    }

    // What is searched: each paragraph, and each table row as one, so words in its cells count as side by side. The small
    // "where you are" line is left out.
    private static IEnumerable<(Control Place, string Text)> Passages(Control card)
    {
        var rows = new HashSet<Control>();
        foreach (var block in card.GetLogicalDescendants().OfType<TextBlock>().Where(block => !block.Classes.Contains("where")))
        {
            var row = block.GetLogicalAncestors().OfType<Border>().FirstOrDefault(border => border.Classes.Contains("row"));
            if (row == null)
            {
                yield return (block, Words(block));
            }
            else if (rows.Add(row))
            {
                yield return (row, string.Join("  ", row.GetLogicalDescendants().OfType<TextBlock>().Select(Words).Where(text => text.Length > 0)));
            }
        }
    }

    private static string Words(TextBlock block) => block.Inlines is { Count: > 0 } runs
        ? string.Concat(runs.OfType<Avalonia.Controls.Documents.Run>().Select(run => run.Text))
        : block.Text ?? "";

    /// <summary>Scrolls to a card: a glide, or at once when the system asks for reduced motion.</summary>
    private async void Glide(Control card, double above = 0)
    {
        var y = (card.TranslatePoint(default, Sections)?.Y ?? 0) - above;
        var to = new Vector(0, Math.Clamp(y, 0, Math.Max(0, Scroll.Extent.Height - Scroll.Viewport.Height)));
        gliding?.Cancel();
        if (MotionPolicy.Reduced)
        {
            Scroll.Offset = to;
            return;
        }
        var cancel = gliding = new CancellationTokenSource();
        var animation = new Animation
        {
            Duration = TimeSpan.FromSeconds(0.2 * MotionPolicy.Slowdown),
            Easing = new Avalonia.Animation.Easings.CubicEaseOut(),
            Children =
            {
                new KeyFrame { Cue = new Cue(0), Setters = { new Setter(ScrollViewer.OffsetProperty, Scroll.Offset) } },
                new KeyFrame { Cue = new Cue(1), Setters = { new Setter(ScrollViewer.OffsetProperty, to) } },
            },
        };
        await animation.RunAsync(Scroll, cancel.Token);
        if (!cancel.IsCancellationRequested)
        {
            Scroll.Offset = to;
        }
    }

    // Selectable, so it can be copied (owner 2026-12-27).
    private static SelectableTextBlock Text(string text, string? kind = null)
    {
        var block = new SelectableTextBlock { Text = text };
        if (kind != null)
        {
            block.Classes.Add(kind);
        }
        return block;
    }

    // A paragraph that starts with a word in bold.
    private static SelectableTextBlock Lead(string lead, string rest)
    {
        var block = new SelectableTextBlock();
        block.Inlines!.Add(new Avalonia.Controls.Documents.Run(lead + " ") { FontWeight = FontWeight.SemiBold });
        block.Inlines.Add(new Avalonia.Controls.Documents.Run(rest));
        return block;
    }

    // The first row is the header. The columns share the width, so nothing ever scrolls sideways.
    private static Control Table(string widths, IReadOnlyList<string[]> rows)
    {
        var table = new StackPanel();
        for (var r = 0; r < rows.Count; r++)
        {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions(widths), ColumnSpacing = 12 };
            for (var c = 0; c < rows[r].Length; c++)
            {
                var cell = Text(rows[r][c], r == 0 ? "head" : null);
                Grid.SetColumn(cell, c);
                grid.Children.Add(cell);
            }
            var row = new Border { Child = grid };
            row.Classes.Add("row");
            table.Children.Add(row);
        }
        return table;
    }

    private static Control Parts(int columns, params Control[] parts)
    {
        var grid = new UniformGrid { Columns = columns };
        grid.Children.AddRange(parts);
        return grid;
    }

    // A card with a picture or a diagram opens large when that is clicked (owner 2026-12-27).
    private Control Card(StandardsPart part)
    {
        var drawing = part.Drawing is { } what ? Draw(what) : null;
        if (drawing == null)
        {
            return Part(part.Title, null, part.Note);
        }
        var click = new Border { Child = drawing, Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Hand), Focusable = true };
        var card = Part(part.Title, click, part.Note);
        void Enlarge() => StandardsEnlarged.Open(card, Part(part.Title, Draw(part.Drawing!), part.Note));
        click.Tapped += (_, _) => Enlarge();
        click.KeyDown += (_, e) =>
        {
            if (e.Key is Key.Enter or Key.Space)
            {
                e.Handled = true;
                Enlarge();
            }
        };
        return card;
    }

    private static Border Part(string title, Control? drawing, string? note)
    {
        var stack = new StackPanel { Spacing = 8 };
        stack.Children.Add(new SelectableTextBlock { Text = title, FontWeight = FontWeight.SemiBold });
        if (drawing != null)
        {
            stack.Children.Add(drawing);
        }
        if (note != null)
        {
            stack.Children.Add(Text(note));
        }
        var part = new Border { Child = stack };
        part.Classes.Add("part");
        return part;
    }

    // A drawing shrinks with its card and never grows past its own size.
    private static Viewbox Drawing(Control drawing) => new() { Child = drawing, StretchDirection = StretchDirection.DownOnly };

    private static IBrush Named(string colour) => colour switch
    {
        "power" => Power,
        "ground" => Ground,
        "setup" => Setup,
        "usb2" => Usb2,
        "usb3" => Fast,
        "extra" => Extra,
        _ => Router,
    };

    private Control Block(StandardsBlock block)
    {
        switch (block)
        {
            case ParagraphBlock paragraph:
                return Text(paragraph.Text);
            case HeadingBlock heading:
                return Text(heading.Text, "title");
            case LeadBlock lead:
                return Lead(lead.Lead, lead.Text);
            case TableContent table:
                return Table(table.Columns, table.Rows);
            case LegendBlock legend:
                return Legend(legend.Items);
            case PartsBlock parts:
                return Parts(parts.PerRow, [.. parts.Parts.Select(Card)]);
            case TreeBlock tree:
                return Tree(tree);
            case LinkBlock link:
                return new HyperlinkButton { Content = link.Text, NavigateUri = link.Url, Padding = default };
            case GoToBlock jump:
                var button = new HyperlinkButton { Content = jump.Text, Padding = default };
                button.Click += (_, _) => Glide(cards[jump.Section]);
                return button;
            default:
                throw new InvalidOperationException($"no drawing for {block.GetType().Name}");
        }
    }

    private Control Draw(StandardsDrawing drawing) => drawing switch
    {
        PictureDrawing picture => Art(picture.Name, picture.Width),
        LanesDrawing lanes => lanes.Cable ? Fast4(lanes.Lanes) : Lanes(lanes.Lanes),
        UsbCDrawing plug => UsbC(plug),
        SocketDrawing socket => Meeting(socket.Turned),
        UsbADrawing plug => APlug(plug.Data, plug.SuperSpeed),
        _ => throw new InvalidOperationException($"no drawing for {drawing.GetType().Name}"),
    };

    private static IBrush Signal(string name) => name switch
    {
        "GND" => Ground,
        "V+" => Power,
        "CC" or "VCONN" => Setup,
        "D+" or "D−" => Usb2,
        "SBU" => Extra,
        _ => Fast,
    };

    // In the theme's own text colour, so it reads in light and dark; the colour of a signal is on its contact.
    private static TextBlock Label(string text, bool dim, double size) => new()
    {
        Text = text,
        FontSize = size,
        FontWeight = FontWeight.SemiBold,
        Opacity = dim ? 0.6 : 1,
        HorizontalAlignment = HorizontalAlignment.Center,
    };

    private static Border Contact(IBrush? colour, double width, double height) => new()
    {
        Width = width,
        Height = height,
        CornerRadius = new CornerRadius(3),
        Background = colour ?? Empty,
        BorderBrush = colour == null ? Ground : Gold,
        BorderThickness = new Thickness(2),
        HorizontalAlignment = HorizontalAlignment.Center,
    };

    // The face of a USB-C plug: a metal shell with a row of contacts above and below. Contacts it does not have are empty.
    private static Control CPlug(Func<string, bool> has, Func<string, bool>? unconnected = null, Func<string, bool>? idle = null)
    {
        StackPanel Row((string Pin, string Name)[] pins, Func<(string Pin, string Name), Control> cell)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            foreach (var pin in pins)
            {
                row.Children.Add(new Panel { Width = 37, Children = { cell(pin) } });
            }
            return row;
        }
        Control Name((string Pin, string Name) pin, bool nameFirst)
        {
            var open = unconnected?.Invoke(pin.Pin) == true;
            var shown = has(pin.Pin) || open;
            shown |= idle?.Invoke(pin.Pin) == true;
            var name = Label(open ? "open" : shown ? pin.Name : "–", !has(pin.Pin) || pin.Name == "GND", pin.Name == "VCONN" || open ? 8 : 12);
            var number = Label(pin.Pin, true, 8);
            return new StackPanel { Children = { nameFirst ? name : number, nameFirst ? number : name } };
        }
        Control Metal2((string Pin, string Name) pin)
        {
            var contact = Contact(has(pin.Pin) ? Signal(pin.Name) : null, 26, 30);
            if (idle?.Invoke(pin.Pin) == true)
            {
                contact.BorderBrush = Gold;
            }
            if (unconnected?.Invoke(pin.Pin) == true)
            {
                // There, with no wire: gold, and hollow.
                contact.BorderBrush = Gold;
                contact.BorderThickness = new Thickness(4);
            }
            return contact;
        }
        var shell = new Border
        {
            Width = 512,
            CornerRadius = new CornerRadius(22),
            Background = Metal,
            Padding = new Thickness(8),
            Child = new Border
            {
                CornerRadius = new CornerRadius(20),
                Background = Cavity,
                Padding = new Thickness(0, 6),
                Child = new StackPanel { Spacing = 18, Children = { Row(Top, Metal2), Row(Bottom, Metal2) } },
            },
        };
        return Drawing(new StackPanel
        {
            Spacing = 4,
            Children = { Row(Top, pin => Name(pin, false)), shell, Row(Bottom, pin => Name(pin, true)) },
        });
    }

    // The socket's face with its two USB 2.0 pairs: the pair the plug meets is lit, the other one waits, outlined.
    private static Control Meeting(bool turned)
    {
        HashSet<string> upper = ["A6", "A7"];
        HashSet<string> lower = ["B6", "B7"];
        return CPlug((turned ? lower : upper).Contains, idle: (turned ? upper : lower).Contains);
    }

    private static Control Legend(IReadOnlyList<(string Text, string Colour)> items)
    {
        var legend = new WrapPanel();
        foreach (var (text, colour) in items)
        {
            legend.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Margin = new Thickness(0, 0, 14, 0),
                Children = { new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(3), Background = Named(colour), VerticalAlignment = VerticalAlignment.Center }, Text(text) },
            });
        }
        return legend;
    }

    private static Control UsbC(UsbCDrawing plug)
    {
        HashSet<string> power = ["A1", "A4", "A9", "A12", "B1", "B4", "B9", "B12", "A5"];
        HashSet<string> two = [.. power, "A6", "A7", "B5"];
        HashSet<string> full = [.. two, "A2", "A3", "A8", "A10", "A11", "B2", "B3", "B8", "B10", "B11"];
        Func<string, bool> has = plug.Kind switch
        {
            "power only" => power.Contains,
            "usb 2.0" => two.Contains,
            "full-featured" => full.Contains,
            _ => _ => true,
        };
        return CPlug(has, plug.OpenPins.Contains);
    }

    // The face of a USB-A plug. Pin order as seen from the front: 4 to 1, and 5 to 9 further in.
    private static Control APlug(bool data, bool superSpeed)
    {
        StackPanel Row(double width, IEnumerable<Control> cells)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            foreach (var cell in cells)
            {
                row.Children.Add(new Panel { Width = width, Children = { cell } });
            }
            return row;
        }
        (string Pin, string Name, IBrush? Colour)[] front =
            [("4", "GND", Ground), ("3", data ? "D+" : "–", data ? Usb2 : null), ("2", data ? "D−" : "–", data ? Usb2 : null), ("1", "V+", Power)];
        (string Pin, string Name, IBrush Colour)[] back =
            [("5", "RX−", Fast), ("6", "RX+", Fast), ("7", "GND", Ground), ("8", "TX−", Fast), ("9", "TX+", Fast)];
        var inside = new StackPanel { Spacing = 14, VerticalAlignment = VerticalAlignment.Bottom };
        if (superSpeed)
        {
            inside.Children.Add(Row(50, back.Select(pin => (Control)Contact(pin.Colour, 26, 22))));
        }
        inside.Children.Add(new Border
        {
            Background = superSpeed ? Usb2 : Empty,
            Padding = new Thickness(0, 6, 0, 8),
            Child = Row(68, front.Select(pin => (Control)Contact(pin.Colour, 42, 30))),
        });
        var all = new StackPanel { Width = 320, Spacing = 4 };
        // Room for the far contacts' names over every plug, so the three line up (owner 2026-12-27).
        var names = Row(50, back.Select(pin => (Control)Label(superSpeed ? $"{pin.Pin} {pin.Name}" : " ", pin.Name == "GND", 11)));
        names.Opacity = superSpeed ? 1 : 0;
        all.Children.Add(names);
        all.Children.Add(new Border
        {
            Height = 120,
            CornerRadius = new CornerRadius(6),
            Background = Metal,
            Padding = new Thickness(14),
            Child = new Border { Background = Cavity, Padding = new Thickness(6, 0, 6, 4), Child = inside },
        });
        all.Children.Add(Row(68, front.Select(pin => (Control)Label($"{pin.Pin} {pin.Name}", pin.Name == "GND", 12))));
        return Drawing(all);
    }

    private static Border Lane(string text, IBrush colour)
    {
        var mark = new Border { Width = 4, Height = 18, CornerRadius = new CornerRadius(2), Background = colour, Margin = new Thickness(0, 0, 10, 0) };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Children = { mark, new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center } } };
        var block = new Border { Child = row };
        block.Classes.Add("row");
        return block;
    }

    private static Control Lanes(IReadOnlyList<(string Text, string Colour)> lanes)
    {
        var stack = new StackPanel();
        stack.Children.AddRange(lanes.Select(lane => Lane(lane.Text, Named(lane.Colour))));
        return stack;
    }

    // The cable's lanes, each a slim line from end to end, with what it carries in words beside it.
    private static Control Fast4(IReadOnlyList<(string Text, string Colour)> lanes)
    {
        var stack = new StackPanel();
        for (var i = 0; i < lanes.Count; i++)
        {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("56,*,64") };
            var line = new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = Named(lanes[i].Colour), VerticalAlignment = VerticalAlignment.Center };
            var lane = new TextBlock { Text = i < 4 ? $"Lane {i + 1}" : "Pair", FontSize = 12, Opacity = 0.6, VerticalAlignment = VerticalAlignment.Center };
            var carries = new TextBlock { Text = lanes[i].Text, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(line, 1);
            Grid.SetColumn(carries, 2);
            grid.Children.AddRange([lane, line, carries]);
            var row = new Border { Child = grid };
            row.Classes.Add("row");
            stack.Children.Add(row);
        }
        return stack;
    }

    private static Border Node(string title, string sub, IBrush colour) => new()
    {
        BorderBrush = colour,
        BorderThickness = new Thickness(2),
        CornerRadius = new CornerRadius(12),
        Padding = new Thickness(12, 8),
        Margin = new Thickness(4, 0),
        Child = new StackPanel
        {
            Children =
            {
                new SelectableTextBlock { Text = title, FontWeight = FontWeight.SemiBold, TextAlignment = TextAlignment.Center },
                new SelectableTextBlock { Text = sub, FontSize = 12, Opacity = 0.6, TextAlignment = TextAlignment.Center },
            },
        },
    };

    // A Border, not a shape: the PDF draws boxes.
    private static Border Line() => new() { Width = 2, Height = 16, Background = Brushes.Gray, HorizontalAlignment = HorizontalAlignment.Center };

    // One line down that parts into three, each ending over the middle of its box.
    private static Control Fork()
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*,*,*,*"), RowDefinitions = new RowDefinitions("Auto,Auto") };
        var across = new Border { Height = 2, Background = Brushes.Gray };
        Grid.SetColumn(across, 1);
        Grid.SetColumnSpan(across, 4);
        grid.Children.Add(across);
        foreach (var column in new[] { 0, 2, 4 })
        {
            var drop = Line();
            Grid.SetColumn(drop, column);
            Grid.SetColumnSpan(drop, 2);
            Grid.SetRow(drop, 1);
            grid.Children.Add(drop);
        }
        return new StackPanel { Children = { Line(), grid } };
    }

    // A chain from the top down; the last step splits into three.
    private static Control Tree(TreeBlock tree)
    {
        var top = Node(tree.Top.Title, tree.Top.Sub, Named(tree.Top.Colour));
        var middle = Node(tree.Middle.Title, tree.Middle.Sub, Named(tree.Middle.Colour));
        top.HorizontalAlignment = middle.HorizontalAlignment = HorizontalAlignment.Center;
        top.Width = middle.Width = 200;
        return new StackPanel
        {
            Spacing = 8,
            Children = { top, Line(), middle, Fork(), Parts(3, [.. tree.Below.Select(node => Node(node.Title, node.Sub, Named(node.Colour)))]) },
        };
    }

    // Our own 3D render of a cable (standards/source/cable-render.py on the database branch).
    private Control Art(string name, double width)
    {
        try
        {
            return Drawing(new Image { Width = width, Source = new Bitmap(new MemoryStream(content.Picture(name))) });
        }
        // A damaged downloaded picture is left out: it must never stop the app from starting.
        catch (Exception)
        {
            return new Panel();
        }
    }
}
