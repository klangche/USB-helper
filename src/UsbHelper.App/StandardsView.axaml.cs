using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Styling;

namespace UsbHelper.App;

/// <summary>
/// The USB standards page (owner 2026-12-27). Every statement must be true: it comes from the USB-IF specifications named under
/// each section, or from USB-Helper's own database. What could not be confirmed is left out, except what the owner chose to add, marked as experience on the page. "Router" is never written alone.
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

    private const string UsbIf = "https://www.usb.org/document-library/";
    private const string TypeC = UsbIf + "usb-type-cr-cable-and-connector-specification-release-24";
    private const string Usb20 = UsbIf + "usb-20-specification";
    private const string Usb32 = UsbIf + "usb-32-revision-11-june-2022";
    private const string Legacy = UsbIf + "usb-31-legacy-cable-and-connector-revision-10";
    private const string Usb4 = UsbIf + "usb4r-specification-v20";

    private const string Pd = UsbIf + "usb-power-delivery";
    private const string Charging = UsbIf + "battery-charging-v12-spec-and-adopters-agreement";
    private const string AudioClass = UsbIf + "audio-devices-rev-20-and-adopters-agreement";
    private const string Files = "https://www.usb.org/sites/default/files/";
    private const string Database = "https://github.com/klangche/USB-helper/tree/database";

    private static readonly (string Pin, string Name)[] Top =
        [("A12", "GND"), ("A11", "RX+"), ("A10", "RX−"), ("A9", "V+"), ("A8", "SBU"), ("A7", "D−"), ("A6", "D+"), ("A5", "CC"), ("A4", "V+"), ("A3", "TX−"), ("A2", "TX+"), ("A1", "GND")];

    private static readonly (string Pin, string Name)[] Bottom =
        [("B1", "GND"), ("B2", "TX+"), ("B3", "TX−"), ("B4", "V+"), ("B5", "VCONN"), ("B6", "D+"), ("B7", "D−"), ("B8", "SBU"), ("B9", "V+"), ("B10", "RX−"), ("B11", "RX+"), ("B12", "GND")];

    private CancellationTokenSource? gliding;

    public StandardsView()
    {
        InitializeComponent();
        Section("Standards and plugs", "Names", "Old name, new name",
            [("USB-IF naming guidelines, 2024", Files + "usb_data_performance_language_usage_guidelines_jan_2024_0.pdf"),
             ("USB 3.2 guidelines", Files + "usb_3_2_language_product_and_packaging_guidelines_final.pdf"),
             ("USB 3.1 guidelines", Files + "usb_3_1_language_product_and_packaging_guidelines_final_0.pdf"),
             ("USB 2.0", Usb20), ("USB4", Usb4)], Names());
        var lengths = Section("Standards and plugs", "Cable lengths", "Practical passive cable lengths", [("USB Type-C 2.5, table 3-1", TypeC), ("USB 2.0, section 7.1.16", Usb20), ("USB 3.1 Legacy Cable, section 5.5.7", Legacy)], Lengths());
        Section("Standards and plugs", "USB-C", "USB-C plugs: fits both ways up", [("USB Type-C 2.5, cable assemblies and pin assignments", TypeC)], UsbC());
        Section("Standards and plugs", "USB-A", "USB-A plugs", [("USB 2.0, table 6-1", Usb20), ("USB 3.1 Legacy Cable, table 5-2 and figure 5-5", Legacy)], UsbA());
        Section("Video and USB4", "Display", "Video over USB-C: DisplayPort Alt Mode",
            [("USB Type-C 2.5, DisplayPort Alt Mode", TypeC), ("MST: USB-Helper database", Database)], Video());
        Section("Video and USB4", "DisplayLink", "DisplayLink",
            [("Synaptics DisplayLink support", "https://support.displaylink.com/knowledgebase/articles/1932214-displaylink-manager-app-for-macos-introduction-in"),
             ("Apple, MacBook Air M1 specs", "https://support.apple.com/en-us/111883"),
             ("Apple, MacBook Air M2 specs", "https://support.apple.com/en-us/111867")], DisplayLink());
        Section("Video and USB4", "USB4", "USB4 routers and hubs", [("USB4 2.0, sections 2.1 and 6.1", Usb4), ("USB 2.0, section 4.1.1", Usb20), ("Macs: USB-Helper database", Database)], Usb4Routers());
        var see = new HyperlinkButton { Content = "See the cable lengths", Padding = default };
        see.Click += (_, _) => Glide(lengths);
        Section("Cables", "Cable types", "How a USB-C cable is built", [("USB Type-C 2.5, cable construction, wire gauges and section 3.7.2 (crosstalk)", TypeC)], CableTypes(see));
        Section("Cables", "E-marker", "The e-marker: the chip in the cable",
            [("USB Type-C 2.5, sections 3.4, 4.5.2.4 and 4.9", TypeC), ("USB Power Delivery 3.3, section 3.2 and table 6.47", Pd)], Emarker());
        Section("Audio", "Audio", "USB audio",
            [("USB 2.0, sections 5.6 and 5.8", Usb20), ("USB 3.2", Usb32), ("USB Audio 2.0 and its data formats", AudioClass), ("USB-Helper database", Database)], Audio());
        Section("Power", "Power", "USB power standards",
            [("USB Type-C 2.5, table 4-19", TypeC), ("USB Power Delivery 3.3, tables 3.1, 3.6 and A.1", Pd), ("Battery Charging 1.2", Charging), ("USB 2.0", Usb20), ("USB 3.2", Usb32)], PowerStandards());
        Section("Power", "Charging", "Charges from USB-A but not from USB-C",
            [("USB Type-C 2.5, sections 2.3.1, 3.6.1 and 4.8.1", TypeC)], ChargingFromC());
        Section("Power", "PD injectors", "PD injectors: adding power in the middle",
            [("USB Type-C 2.5, sections 2.2 and 4.10", TypeC), ("USB Power Delivery 3.3, chapter 10", Pd)], Injectors());
        Scroll.ScrollChanged += (_, _) => ShowCurrent();
        ShowCurrent();
    }

    // The cards in page order, each with its button in the "Go to section" popup.
    private readonly List<(Border Card, string Name, RadioButton Button)> sections = [];

    /// <summary>One card, with its button in its group in the popup.</summary>
    private Border Section(string group, string jump, string title, (string Text, string Url)[] sources, IEnumerable<Control> body)
    {
        var stack = new StackPanel { Spacing = 8 };
        stack.Children.Add(Text(title, "title"));
        stack.Children.AddRange(body);
        var from = new WrapPanel();
        from.Children.Add(new TextBlock { Text = "Source:", FontSize = 12, Opacity = 0.6, VerticalAlignment = VerticalAlignment.Center });
        foreach (var (text, url) in sources)
        {
            from.Children.Add(new HyperlinkButton { Content = text, NavigateUri = new Uri(url), FontSize = 12, Padding = new Thickness(8, 0, 0, 0) });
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

    private void OpenSections(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Popup.ShowAt(Scroll);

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
        GoTo.Content = "Go to section: " + current.Name;
        // Each group's buttons are alone in their panel, so the others are cleared here.
        foreach (var each in sections)
        {
            each.Button.IsChecked = each.Button == current.Button;
        }
    }

    private async void SavePdfClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        try
        {
            if (TopLevel.GetTopLevel(this) is not { } top)
            {
                return;
            }
            var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Export USB standards",
                SuggestedFileName = "usb-standards.pdf",
                DefaultExtension = "pdf",
                FileTypeChoices = [new FilePickerFileType("PDF") { Patterns = ["*.pdf"] }],
            });
            if (file == null)
            {
                return;
            }
            var bytes = Report.StandardsPdf.Make(DateTime.Now);
            await using (var stream = await file.OpenWriteAsync())
            {
                await stream.WriteAsync(bytes);
            }
            PdfResult.Text = "Saved " + file.Name;
        }
        catch (Exception ex)
        {
            PdfResult.Text = "Could not save the PDF: " + ex.Message;
        }
    }

    /// <summary>Scrolls to a card: a glide, or at once when the system asks for reduced motion.</summary>
    private async void Glide(Control card)
    {
        var y = card.TranslatePoint(default, Sections)?.Y ?? 0;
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

    private static TextBlock Text(string text, string? kind = null)
    {
        var block = new TextBlock { Text = text };
        if (kind != null)
        {
            block.Classes.Add(kind);
        }
        return block;
    }

    // A paragraph that starts with a word in bold.
    private static TextBlock Lead(string lead, string rest)
    {
        var block = new TextBlock();
        block.Inlines!.Add(new Avalonia.Controls.Documents.Run(lead + " ") { FontWeight = FontWeight.SemiBold });
        block.Inlines.Add(new Avalonia.Controls.Documents.Run(rest));
        return block;
    }

    // The first row is the header. The columns share the width, so nothing ever scrolls sideways.
    private static Control Table(string widths, params string[][] rows)
    {
        var table = new StackPanel();
        for (var r = 0; r < rows.Length; r++)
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

    private static Border Part(string title, Control drawing, string? note)
    {
        var stack = new StackPanel { Spacing = 8 };
        stack.Children.Add(new TextBlock { Text = title, FontWeight = FontWeight.SemiBold });
        stack.Children.Add(drawing);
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

    private static IEnumerable<Control> Names() =>
    [
        Table("*,2*,*,*,2*",
            ["Speed", "First called", "Renamed", "Renamed again", "Name today"],
            ["1.5 Mbps", "Low speed", "", "", "Low speed"],
            ["12 Mbps", "Full speed", "", "", "Full speed"],
            ["480 Mbps", "High speed (USB 2.0)", "", "", "High speed (USB 2.0)"],
            ["5 Gbps", "USB 3.0 SuperSpeed", "USB 3.1 Gen 1", "USB 3.2 Gen 1", "USB 5Gbps"],
            ["10 Gbps", "USB 3.1 Gen 2", "USB 3.2 Gen 2", "", "USB 10Gbps"],
            ["20 Gbps", "USB 3.2 Gen 2×2", "", "", "USB 20Gbps"],
            ["40 Gbps", "USB4", "", "", "USB 40Gbps"],
            ["80 Gbps", "USB4 Version 2.0", "", "", "USB 80Gbps"]),
    ];

    private static IEnumerable<Control> Lengths() =>
    [
        Table("2*,*,3*",
            ["Cable", "Speed", "Length"],
            ["USB-A to USB-B", "480 Mbps", "about 5 m (set by cable delay: 26 ns, at most 5.2 ns per metre)"],
            ["USB-A to USB-B", "5 Gbps", "no set length (signal loss and voltage drop limit it)"],
            ["USB-C to USB-C", "480 Mbps", "4 m"],
            ["USB-C to USB-C", "5 Gbps", "2 m"],
            ["USB-C to USB-C", "10 Gbps", "1 m"],
            ["USB-C to USB-C", "20 Gbps", "1 m (2 m over USB4)"],
            ["USB-C to USB-C", "40 Gbps", "0.8 m"],
            ["USB-C to USB-C", "80 Gbps", "0.8 m"]),
        Text("The USB-C lengths are practical lengths from the specification, not hard limits."),
    ];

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

    private static Control Legend()
    {
        var legend = new WrapPanel();
        foreach (var (colour, text) in new[] { (Power, "Power"), (Ground, "Ground"), (Setup, "Setup (CC, VCONN)"), (Usb2, "USB 2.0"), (Fast, "Fast data"), (Extra, "Sideband") })
        {
            legend.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Margin = new Thickness(0, 0, 14, 0),
                Children = { new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(3), Background = colour, VerticalAlignment = VerticalAlignment.Center }, Text(text) },
            });
        }
        return legend;
    }

    private static IEnumerable<Control> UsbC()
    {
        HashSet<string> power = ["A1", "A4", "A9", "A12", "B1", "B4", "B9", "B12", "A5"];
        HashSet<string> two = [.. power, "A6", "A7", "B5"];
        HashSet<string> full = [.. two, "A2", "A3", "A8", "A10", "A11", "B2", "B3", "B8", "B10", "B11"];
        return
        [
            Lead("Full-featured cable:", "the USB-C cable that has the fast data wires. It carries USB 3.2 and USB4 as well as USB 2.0, and always has an electronic marker chip that says what it can do."),
            Table("2*,*,*,*",
                ["", "Power only", "USB 2.0", "Full-featured"],
                ["Power", "Yes", "Yes", "Yes"],
                ["USB 2.0 data", "No", "Yes", "Yes"],
                ["USB 3.2 and USB4", "No", "No", "Yes, up to the speed it is rated for"],
                ["DisplayPort Alt Mode", "No", "No", "Yes"],
                ["Electronic marker", "Not defined", "Only needed above 3 A", "Always"]),
            Legend(),
            Parts(3,
                Part("Power only", CPlug(power.Contains), "Power and CC, no data. The specification has no charging-only cable; it allows a power-only plug only on a cable fixed to a device that is not a charger."),
                Part("USB 2.0", CPlug(two.Contains), "One USB 2.0 pair. No fast data."),
                Part("Full-featured", CPlug(full.Contains), "The USB 2.0 pair and all the fast data wires.")),
            Text("4x USB 2.0 contacts in the socket, 2x in the plug", "title"),
            Text("The cable has one pair of USB 2.0 wires, D+ and D−, so the plug only needs 2x contacts: A6 and A7. The socket cannot know which way up the plug will go in, so it has the pair twice: A6 and A7 on one side, B7 and B6 on the other. Either way, the plug's 2x contacts meet one of the two, and the port uses that one."),
            Parts(2,
                Part("Plug one way up", Meeting(false), "The socket's face: the plug's pair meets A6 and A7. B7 and B6 are not used."),
                Part("Plug turned over", Meeting(true), "The same pair now meets B6 and B7. A6 and A7 are not used.")),
            Text("The extra pins B6 and B7: three levels", "title"),
            Parts(3,
                Part("Best: not there", CPlug(full.Contains), "Follows the specification: it says B6 and B7 “should not” be in the plug."),
                Part("There, but not connected", CPlug(full.Contains, pin => pin is "B6" or "B7"), "Goes against that recommendation, which is not a ban. No wire is connected, and in a USB 2.0 cable unused pins must be left open."),
                Part("Connected, 4x wires", CPlug(_ => true), "Does not follow the specification. Its cable wiring has one USB 2.0 pair, D+ and D−.")),
            Text("Why extra wires can cause trouble: a socket may join its two pairs, so anything extra connected to the second pair sits on the same USB 2.0 data line. The specification keeps that join short, at most 3.5 mm, and says extra wiring there must not disturb USB."),
            Text("A separate contact, CC, tells the port which way up the plug is."),
        ];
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
        if (superSpeed)
        {
            all.Children.Add(Row(50, back.Select(pin => (Control)Label($"{pin.Pin} {pin.Name}", pin.Name == "GND", 11))));
        }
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

    private static IEnumerable<Control> UsbA() =>
    [
        Parts(3,
            Part("Charging only", APlug(false, false), "Power and ground only, no data wires. The specification defines no such plug."),
            Part("USB 2.0", APlug(true, false), "Four contacts."),
            Part("USB 3", APlug(true, true), "Four contacts in front, five more further in. It only fits one way up.")),
    ];

    // One row of a list: a slim colour mark, then the words in the theme's own colour.
    private static Border Block(string text, IBrush colour)
    {
        var mark = new Border { Width = 4, Height = 18, CornerRadius = new CornerRadius(2), Background = colour, Margin = new Thickness(0, 0, 10, 0) };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Children = { mark, new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center } } };
        var block = new Border { Child = row };
        block.Classes.Add("row");
        return block;
    }

    private static Control Lanes(params (string Text, IBrush Colour)[] lanes)
    {
        var stack = new StackPanel();
        stack.Children.AddRange(lanes.Select(lane => Block(lane.Text, lane.Colour)));
        return stack;
    }

    // The cable's lanes, each a slim line from end to end, with what it carries in words beside it.
    private static Control Fast4(params (string Text, IBrush Colour)[] lanes)
    {
        var stack = new StackPanel();
        for (var i = 0; i < lanes.Length; i++)
        {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("56,*,64") };
            var line = new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = lanes[i].Colour, VerticalAlignment = VerticalAlignment.Center };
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

    private static IEnumerable<Control> Video()
    {
        var video = ("Video", Extra);
        var usb3 = ("USB 3", Fast);
        var usb2 = ("USB 2.0", Usb2);
        return
        [
            Text("A full-featured USB-C cable has four fast lanes. DisplayPort Alt Mode hands some or all of them to video. USB 2.0 has its own wires and keeps working."),
            Parts(2,
                Part("Video on all four lanes", Fast4(video, video, video, video, usb2), "Most video, but other devices only get USB 2.0."),
                Part("Video on two lanes", Fast4(video, video, usb3, usb3, usb2), "Half the lanes for video, USB 3 stays for devices.")),
            Lead("More screens on one cable (MST):", "one DisplayPort link is split to several screens. In USB-Helper's database, Windows on Intel and AMD can extend the desktop this way, and macOS cannot."),
        ];
    }

    private static IEnumerable<Control> DisplayLink() =>
    [
        Table("*,2*,2*",
            ["", "DisplayPort Alt Mode", "DisplayLink"],
            ["How the picture travels", "Real video signal on the cable lanes", "Compressed and sent as USB data"],
            ["Software", "Built in", "Driver needed. On Mac it also needs the Screen Recording permission"],
            ["Downside", "Limited by what the computer can drive", "Protected video may not show"],
            ["Used for", "Normal screens", "More screens than the computer can drive itself"]),
        Lead("Two screens on one cable with a Mac:", "macOS does not extend the desktop over MST. A DisplayLink dock can give two screens on one cable, also on an M1 or M2 MacBook Air, which drives only one external screen itself."),
    ];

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
                new TextBlock { Text = title, FontWeight = FontWeight.SemiBold, TextAlignment = TextAlignment.Center },
                new TextBlock { Text = sub, FontSize = 12, Opacity = 0.6, TextAlignment = TextAlignment.Center },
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

    private static IEnumerable<Control> Usb4Routers()
    {
        var hub = ("USB 2.0 hub", Usb2);
        var hub3 = ("USB 3 hub", Fast);
        var computer = Node("Computer", "host USB4 router", Usb2);
        var dock = Node("USB4 hub or dock", "USB4 router", Usb2);
        computer.HorizontalAlignment = dock.HorizontalAlignment = HorizontalAlignment.Center;
        computer.Width = dock.Width = 200;
        return
        [
            Parts(3,
                Part("Regular USB hub", Lanes(hub3, hub), "Passes USB on. Nothing else."),
                Part("Dock without USB4 or Thunderbolt", Lanes(hub3, hub, ("Video, network and other ports", Ground)), "Hubs plus extra ports. With DisplayPort Alt Mode, video takes fixed lanes of the cable."),
                Part("USB4 hub or dock", Lanes(("USB4 router", Router), hub3, hub, ("PCIe switch", Ground)), "The USB4 router shares the link between USB, video and PCIe as needed.")),
            Table("*,*,*,*",
                ["", "Regular USB hub", "Dock without USB4 or Thunderbolt", "USB4 hub or dock"],
                ["USB4 router", "No", "No", "Yes"],
                ["Sharing the cable", "USB only", "Fixed lanes when video uses Alt Mode", "Moves to whoever needs it"],
                ["Counts as a USB tier", "Yes", "Yes, every hub inside it", "Yes, its USB 3 and USB 2.0 hubs"],
                ["Chain limit", "7 USB tiers (at most 5 hubs)", "7 USB tiers (at most 5 hubs)", "7 USB tiers, and at most 5 USB4 routers in one chain below the computer's"]),
            Text("Some computers use a hub of their own. In USB-Helper's database, M-series Macs do, and a measured M1 Max reports a limit of 6 tiers instead of 7."),
            Text("How a USB4 setup connects", "title"),
            computer,
            Line(),
            dock,
            Fork(),
            Parts(3, Node("Screen", "from a DisplayPort tunnel", Extra), Node("USB drive", "over a USB 3 tunnel", Fast), Node("Another USB4 hub", "USB4 router", Usb2)),
            Lead("USB4 router:", "the part that manages and routes traffic. The computer has the host USB4 router at the top; each USB4 hub and device below has its own."),
            Lead("Tunnels:", "USB 3, DisplayPort and PCIe share one link, and the bandwidth is shared as needed. USB 2.0 runs beside them on its own wires."),
            Lead("USB4 hubs:", "one has a USB4 router, a USB 3 hub, a USB 2.0 hub and a PCIe switch. It must also work with USB 3.2 and USB 2.0 devices."),
        ];
    }

    // Our own 3D render of a cable (scripts/cable-render.py).
    private static Control Art(string name, double width) => Drawing(new Image
    {
        Width = width,
        Source = new Bitmap(AssetLoader.Open(new Uri($"avares://UsbHelper/Assets/cables/{name}.webp"))),
    });

    private static IEnumerable<Control> Emarker() =>
    [
        Text("A small chip in the cable that answers when a charger or computer asks what the cable can carry and how fast it is."),
        Parts(1, Part("The e-marker chip in a USB-C plug", Art("emarker", 720), "The black chip in the middle of the circuit board. Needed for more than 3 A and in every full-featured cable.")),
        Parts(1, Part("Without the chip", Art("plug-plain", 720), "Fine for USB 2.0 up to 3 A, which is 60 W.")),
        Table("*,2*,2*",
            ["USB-C to USB-C cable", "Without", "With"],
            ["Current", "At most 3 A", "Up to 5 A, if the chip says so"],
            ["USB PD power", "At most 60 W", "Up to 100 W, or 240 W with an Extended Power Range cable"],
            ["USB 3.2 and USB4 speed", "No", "Yes, in a full-featured cable"],
            ["What the cable tells", "Nothing", "Current, speed and maker"]),
        Text("Where the chips sit", "title"),
        Parts(1, Part("One chip in the cable", Art("plug-one", 720), "The wire that powers the chip (VCONN, drawn in amber) runs through the cable, so either end can power it. Answers as SOP′.")),
        Parts(1, Part("A chip at each end", Art("plug-each", 720), "The VCONN wire does not run through, so each end needs its own chip, and only the powered one answers, as SOP′.")),
        Parts(1, Part("Two chips powered at once", Art("plug-two", 720), "Active cables can have a second one. One answers as SOP′ and the other as SOP″.")),
        Text("Each cable is cut open in one short place to show its wires. VCONN is the thick amber one in the middle."),
        Text("SOP′ and SOP″ are the two addresses a charger or computer can use to talk to the cable. USB Power Delivery does not call them master and slave."),
        Lead("Which to choose:", "the marked cable is the better one and the one to buy when in doubt: it is required above 60 W and for fast data. For USB 2.0 and charging up to 60 W, a cable without the chip is within the specification."),
        Text("USB-Helper does not read the e-marker."),
    ];

    private static IEnumerable<Control> CableTypes(Control see) =>
    [
        Text("Peeled open: 3D renders, not to scale", "title"),
        Legend(),
        Parts(1, Part("Power only", Art("power-only", 720), null)),
        Parts(1, Part("Twisted pair", Art("usb2", 720), null)),
        Parts(1, Part("Shielded pairs", Art("full-featured", 720), null)),
        Parts(1, Part("Micro coaxial", Art("full-coax", 720), null)),
        Parts(1, Part("Triple-shielded graphene", Art("graphene", 720), null)),
        Text("Power only is allowed only on a cable fixed to a device that is not a charger. Twisted pair is a USB 2.0 cable."),
        Text("The last three are ways to build a full-featured cable. The graphene one is a construction example: each coax has a graphene shield, each pair a second one and the whole cable a third, with no metal shield drawn."),
        Text("How a pair of wires is built", "title"),
        Parts(3,
            Part("Plain twisted pair", Art("twisted", 300), null),
            Part("Shielded pair", Art("shielded", 300), null),
            Part("Micro coaxial", Art("micro-coax", 300), null)),
        Text("The plain twisted pair is what the USB 2.0 wires in a USB-C cable typically are. Shielded or twin-axial pairs and micro coaxial are ways to build the fast wires; with micro coaxial each wire has its own shield, so no extra drain wire is needed."),
        Text("Thicker wire loses less signal but makes a stiffer cable."),
        Lead("Interference:", "in a full-featured cable the fast wires can disturb the USB 2.0 pair (crosstalk), and the specification limits how much. A USB 2.0 cable has no fast wires, so it has none of that crosstalk."),
        Lead("From pro AV experience, not a specification:", "a USB 2.0 cable often works more reliably than a full-featured USB-C cable, unless that one is very good."),
        Lead("Longer micro coax cables:", "one manufacturer sells passive micro coax USB-C cables up to 5 m, listed up to 20 Gbps, and says they have less interference and signal loss and more flexibility than twisted pair. These are the manufacturer's claims: the specification's practical length at 20 Gbps is 1 m, or 2 m over USB4."),
        new HyperlinkButton
        {
            Content = "Read more: the manufacturer's page",
            NavigateUri = new Uri("https://www.purelink.com/blog/purelink-launches-pureinstall-micro-coax-usb-c-cable-range"),
            Padding = default,
        },
        Lead("Opinion, not a specification:", "graphene shielding is new, and we expect it to become the common standard."),
        Lead("Graphene shielding:", "one manufacturer lists graphene nano shielding on its 20 Gbps USB-C cables, as double shielded with graphene and aluminium foil. This is the manufacturer's claim; that cable keeps a metal foil, graphene is not a USB requirement, and no all-graphene cable is claimed here."),
        new HyperlinkButton
        {
            Content = "Read more: the graphene-shielded cable",
            NavigateUri = new Uri("https://www.purelink.com/en/connection-cables/usb/20839/usb4-gen2-usb-c-to-usb-c-cable-black-1.50m-single-cable?c=2285"),
            Padding = default,
        },
        see,
    ];
    private static IEnumerable<Control> Audio() =>
    [
        Lead("USB-Helper's tier warning for audio:", "USB-Helper's own guide warns above 4 tiers. It is its own number, not from a specification. The computer's own hubs count. From 5 tiers there is a warning, and more than 7, the USB limit, is a fault."),
        Text("Two ways to send data", "title"),
        Table("2*,3*,3*",
            ["", "Isochronous", "Bulk"],
            ["Room on the bus", "Reserved in advance", "Whatever is free"],
            ["Timing", "Delay has a limit", "No promise"],
            ["A damaged packet", "Not sent again", "Sent again"],
            ["Made for", "Live sound and video", "Files and other data"]),
        Text("Both are digital. USB Audio Class devices send the sound as numbers, in isochronous transfers."),
        Text("Is USB 2.0 enough for a studio?", "title"),
        Table("3*,2*",
            ["32-bit audio", "Data each second"],
            ["2 channels at 96 kHz", "0.8 MB"],
            ["32 channels at 96 kHz", "12.3 MB"],
            ["64 channels at 48 kHz", "12.3 MB"],
            ["Most one USB 2.0 High speed (480 Mbps) isochronous stream can carry", "24.6 MB"]),
        Text("Yes, for these: USB 2.0 High speed has room, 32-bit float included. USB 3 has the same two kinds of transfer and more room."),
        Lead("The cable does not choose the transfer:", "the device does. The port, cable, hubs and device all have to support USB 3 speed. A USB 2.0 audio device uses the USB 2.0 wires even through USB 3 ports and hubs."),
    ];

    private static IEnumerable<Control> PowerStandards() =>
    [
        Text("The charger and the device agree on a level. A later row in this table wins over an earlier one."),
        Table("2*,*,2*,2*",
            ["Standard", "Voltage", "Most current", "Agreed by"],
            ["USB 2.0", "5 V", "100 mA at first, 500 mA after setup", "USB data"],
            ["USB 3.2", "5 V", "150 mA at first, 900 mA after setup (two lanes: 250 mA, then 1.5 A)", "USB data"],
            ["Battery Charging (BC 1.2)", "5 V", "1.5 A", "Signals on D+ and D−"],
            ["USB-C current", "5 V", "1.5 A or 3 A", "A resistor on CC"],
            ["USB Power Delivery (PD)", "up to 48 V", "5 A, 240 W", "Messages on CC"]),
        Text("USB PD: what a charger offers", "title"),
        Table("2*,3*,3*",
            ["Charger rating", "Fixed voltages", "Cable"],
            ["up to 15 W", "5 V", "Any USB-C"],
            ["over 15 up to 27 W", "5, 9 V", "Any USB-C"],
            ["over 27 up to 45 W", "5, 9, 15 V", "Any USB-C"],
            ["over 45 up to 100 W", "5, 9, 15, 20 V", "Over 60 W needs a 5 A cable"],
            ["over 100 up to 140 W", "also 28 V", "Extended Power Range cable"],
            ["over 140 up to 180 W", "also 36 V", "Extended Power Range cable"],
            ["over 180 up to 240 W", "also 48 V", "Extended Power Range cable"]),
        Lead("Adjustable voltage:", "besides the fixed steps a charger can offer a voltage the device tunes: PPS (Programmable Power Supply) and AVS (Adjustable Voltage Supply)."),
        Text("USB PD versions", "title"),
        Table("*,3*",
            ["Version", "First released"],
            ["PD 1.0", "July 2012"],
            ["PD 2.0", "August 2014"],
            ["PD 3.0", "December 2015"],
            ["PD 3.1", "May 2021"],
            ["PD 3.2", "October 2023"],
            ["PD 3.3", "October 2026"]),
    ];

    private static IEnumerable<Control> ChargingFromC() =>
    [
        Text("A USB-A charger has 5 V on its port all the time. A USB-C charger keeps the power off until it finds a resistor (Rd, 5.1 kΩ) on the CC contact of what is plugged in. A USB-C product without that resistor gets nothing from a USB-C charger, but the USB-A to USB-C cable in the box still powers it. A product that behaves like this is likely missing it."),
        Parts(3,
            Part("USB-A charger and the A-to-C cable", Text("Works."), null),
            Part("USB-C charger and a C-to-C cable", Text("Nothing happens: the charger finds no resistor."), null),
            Part("USB-C charger, a USB-C to USB-A adapter, then the A-to-C cable", Text("Can work: the adapter has the resistor, so the charger switches on. The specification makes this adapter for a device plugged straight into it, and does not guarantee it with a cable after it."), null)),
        Lead("The real fix is in the product:", "a 5.1 kΩ resistor from each of its two CC contacts to ground. Only the maker can do that."),
    ];

    private static IEnumerable<Control> Injectors() =>
    [
        Text("The specification defines no PD injector. It lists the cables and adapters it allows, and a part that only pushes extra power into a USB-C connection is not one of them. Four ways to try, three of them in the specification:"),
        Parts(2,
            Part("1. Power only, spliced in", Text("Not in the specification. The computer and the added charger never agree on the power."), null),
            Part("2. Pass the talk through", Text("Called Charge-Through. Power and CC go straight through, so the computer agrees the power with the charger. The box itself is a USB device, no data goes on to the charger, and the computer must not switch the port to video."), null),
            Part("3. Take over the talk", Text("A powered accessory for a video mode (Alt Mode) makes its own agreement with each side, and may change the voltage in between."), null),
            Part("4. A hub or dock that charges", Text("It takes power from a charger and feeds the computer. It adds at least one USB hub, so it costs at least one USB tier."), null)),
        Lead("What happens to video:", "a USB 2.0 or USB 3 hub does not pass DisplayPort Alt Mode on. A hub or dock can still give a screen: with its own output (DisplayPort Alt Mode or DisplayLink), or through a USB4 DisplayPort tunnel."),
    ];

}
