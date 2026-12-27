using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;

namespace UsbHelper.App;

/// <summary>
/// The USB standards page (owner 2026-12-27). Every statement must be true: it comes from the USB-IF specifications named under
/// each section, or from USB-Helper's own database. What could not be confirmed is left out. "Router" is never written alone.
/// </summary>
public partial class StandardsView : UserControl
{
    // What a contact carries. The colours are information, like the status colours, and are the same in every theme.
    private static readonly IBrush Power = Brush.Parse("#E5484D");
    private static readonly IBrush Ground = Brush.Parse("#4A4F58");
    private static readonly IBrush Setup = Brush.Parse("#F5A524");
    private static readonly IBrush Usb2 = Brush.Parse("#007AFF");
    private static readonly IBrush Fast = Brush.Parse("#17A589");
    private static readonly IBrush Extra = Brush.Parse("#8E4EC6");
    private static readonly IBrush Empty = Brush.Parse("#2C3038");
    private static readonly IBrush Metal = Brush.Parse("#B9C0C9");
    private static readonly IBrush Cavity = Brush.Parse("#1B1E24");
    private static readonly IBrush Gold = Brush.Parse("#E7C873");
    private static readonly IBrush Router = Brush.Parse("#F08C00");

    private const string UsbIf = "https://www.usb.org/document-library/";
    private const string TypeC = UsbIf + "usb-type-cr-cable-and-connector-specification-release-24";
    private const string Usb20 = UsbIf + "usb-20-specification";
    private const string Usb32 = UsbIf + "usb-32-revision-11-june-2022";
    private const string Legacy = UsbIf + "usb-31-legacy-cable-and-connector-revision-10";
    private const string Usb4 = UsbIf + "usb4r-specification-v20";

    private static readonly (string Pin, string Name)[] Top =
        [("A12", "GND"), ("A11", "RX+"), ("A10", "RX−"), ("A9", "V+"), ("A8", "SBU"), ("A7", "D−"), ("A6", "D+"), ("A5", "CC"), ("A4", "V+"), ("A3", "TX−"), ("A2", "TX+"), ("A1", "GND")];

    private static readonly (string Pin, string Name)[] Bottom =
        [("B1", "GND"), ("B2", "TX+"), ("B3", "TX−"), ("B4", "V+"), ("B5", "VCONN"), ("B6", "D+"), ("B7", "D−"), ("B8", "SBU"), ("B9", "V+"), ("B10", "RX−"), ("B11", "RX+"), ("B12", "GND")];

    private CancellationTokenSource? gliding;

    public StandardsView()
    {
        InitializeComponent();
        Section("Names", "Old name, new name", [("USB 2.0", Usb20), ("USB 3.2", Usb32), ("USB4", Usb4)], Names());
        var lengths = Section("Cable lengths", "Longest passive cable", [("USB Type-C 2.5, table 3-1", TypeC), ("USB 2.0, section 7.1.16", Usb20), ("USB 3.1 Legacy Cable, section 5.5.7", Legacy)], Lengths());
        Section("USB-C", "USB-C plugs: fits both ways up", [("USB Type-C 2.5, cable assemblies and pin assignments", TypeC)], UsbC());
        Section("USB-A", "USB-A plugs", [("USB 2.0, table 6-1", Usb20), ("USB 3.1 Legacy Cable, table 5-2 and figure 5-5", Legacy)], UsbA());
        Section("Display", "Video over USB-C: DisplayPort Alt Mode",
            [("USB Type-C 2.5, DisplayPort Alt Mode", TypeC), ("MST: USB-Helper database", "https://github.com/klangche/USB-helper/tree/database")], Video());
        Section("DisplayLink", "DisplayLink",
            [("Synaptics DisplayLink support", "https://support.displaylink.com/knowledgebase/articles/1932214-displaylink-manager-app-for-macos-introduction-in"),
             ("Apple, MacBook Air tech specs", "https://support.apple.com/en-us/111883")], DisplayLink());
        Section("USB4", "USB4 routers and hubs", [("USB4 2.0, sections 2.1 and 6.1", Usb4), ("USB 2.0, section 4.1.1", Usb20)], Usb4Routers());
        var see = new HyperlinkButton { Content = "See the cable lengths", Padding = default };
        see.Click += (_, _) => Glide(lengths);
        Section("Cable types", "How a USB-C cable is built", [("USB Type-C 2.5, cable construction and wire gauges", TypeC)], CableTypes(see));
    }

    /// <summary>One card with its button at the top of the page.</summary>
    private Border Section(string jump, string title, (string Text, string Url)[] sources, IEnumerable<Control> body)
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
        var button = new Button { Content = jump, Margin = new Thickness(0, 0, 8, 8) };
        button.Click += (_, _) => Glide(card);
        Jumps.Children.Add(button);
        return card;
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

    private static TextBlock Label(string text, IBrush? colour, double size) => new()
    {
        Text = text,
        FontSize = size,
        FontWeight = FontWeight.SemiBold,
        Foreground = colour ?? Brushes.Gray,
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
    private static Control CPlug(Func<string, bool> has, Func<string, bool>? unconnected = null)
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
            var name = Label(open ? "open" : shown ? pin.Name : "–", has(pin.Pin) && pin.Name != "GND" ? Signal(pin.Name) : null, pin.Name == "VCONN" || open ? 8 : 12);
            var number = Label(pin.Pin, null, 8);
            return new StackPanel { Children = { nameFirst ? name : number, nameFirst ? number : name } };
        }
        Control Metal2((string Pin, string Name) pin)
        {
            var contact = Contact(has(pin.Pin) ? Signal(pin.Name) : null, 26, 30);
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

    // The socket's two USB 2.0 pairs, with the plug's one pair above the upper or below the lower, joined to the one it meets.
    private static Control Meeting(bool turned)
    {
        static StackPanel Pair(string who, string first, string second, bool used) => new()
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Center,
            Children =
            {
                new TextBlock { Text = who, Width = 110, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Opacity = used ? 1 : 0.5 },
                Named(first, used),
                Named(second, used),
            },
        };
        static Border Named(string name, bool used) => new()
        {
            Width = 64,
            Height = 30,
            CornerRadius = new CornerRadius(3),
            Background = used ? Usb2 : Empty,
            BorderBrush = used ? Gold : Ground,
            BorderThickness = new Thickness(2),
            Child = new TextBlock { Text = name, FontSize = 11, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        var plug = turned ? Pair("Plug", "A7 D−", "A6 D+", true) : Pair("Plug", "A6 D+", "A7 D−", true);
        var upper = Pair("Socket, top", "A6 D+", "A7 D−", !turned);
        var lower = Pair("Socket, bottom", "B7 D−", "B6 D+", turned);
        var join = new Rectangle { Width = 2, Height = 12, Fill = Usb2, Margin = new Thickness(118, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
        var stack = new StackPanel { Spacing = 4 };
        stack.Children.AddRange(turned ? [upper, lower, join, plug] : [plug, join, upper, lower]);
        return Drawing(stack);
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
                ["", "Charging only", "USB 2.0", "Full-featured"],
                ["Power", "Yes", "Yes", "Yes"],
                ["USB 2.0 data", "No", "Yes", "Yes"],
                ["USB 3.2 and USB4", "No", "No", "Yes, up to the speed it is rated for"],
                ["DisplayPort Alt Mode", "No", "No", "Yes"],
                ["Electronic marker", "Not defined", "Only needed above 3 A", "Always"]),
            Legend(),
            Parts(3,
                Part("Charging only", CPlug(power.Contains), "Power and CC, no data. The specification has no charging-only cable; it allows a power-only plug only on a cable fixed to a device that is not a charger."),
                Part("USB 2.0", CPlug(two.Contains), "One USB 2.0 pair. No fast data."),
                Part("Full-featured", CPlug(full.Contains), "The USB 2.0 pair and all the fast data wires.")),
            Text("4x USB 2.0 contacts in the socket, 2x in the plug", "title"),
            Text("The cable has one pair of USB 2.0 wires, D+ and D−, so the plug only needs 2x contacts: A6 and A7. The socket cannot know which way up the plug will go in, so it has the pair twice: A6 and A7 on one side, B7 and B6 on the other. Either way, the plug's 2x contacts meet one of the two, and the port uses that one."),
            Parts(2,
                Part("Plug one way up", Meeting(false), "The plug's pair meets the socket's A6 and A7."),
                Part("Plug turned over", Meeting(true), "The same pair now meets the socket's B6 and B7.")),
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
            all.Children.Add(Row(50, back.Select(pin => (Control)Label($"{pin.Pin} {pin.Name}", pin.Name == "GND" ? null : pin.Colour, 11))));
        }
        all.Children.Add(new Border
        {
            Height = 120,
            CornerRadius = new CornerRadius(6),
            Background = Metal,
            Padding = new Thickness(14),
            Child = new Border { Background = Cavity, Padding = new Thickness(6, 0, 6, 4), Child = inside },
        });
        all.Children.Add(Row(68, front.Select(pin => (Control)Label($"{pin.Pin} {pin.Name}", pin.Name == "GND" ? null : pin.Colour, 12))));
        return Drawing(all);
    }

    private static IEnumerable<Control> UsbA() =>
    [
        Parts(3,
            Part("Charging only", APlug(false, false), "Power and ground only."),
            Part("USB 2.0", APlug(true, false), "Four contacts."),
            Part("USB 3", APlug(true, true), "Four contacts in front, five more further in. It only fits one way up.")),
    ];

    private static Border Block(string text, IBrush colour) => new()
    {
        Background = colour,
        CornerRadius = new CornerRadius(8),
        Padding = new Thickness(12, 4),
        Child = new TextBlock { Text = text, Foreground = Brushes.White, FontWeight = FontWeight.SemiBold, TextAlignment = TextAlignment.Center },
    };

    private static Control Lanes(params (string Text, IBrush Colour)[] lanes)
    {
        var stack = new StackPanel { Spacing = 4 };
        stack.Children.AddRange(lanes.Select(lane => Block(lane.Text, lane.Colour)));
        return stack;
    }

    private static IEnumerable<Control> Video()
    {
        var video = ("Video", Extra);
        var usb3 = ("USB 3", Fast);
        var usb2 = ("USB 2.0", Usb2);
        return
        [
            Text("A USB-C cable has four fast lanes. DisplayPort Alt Mode hands some or all of them to video. USB 2.0 has its own wires and keeps working."),
            Parts(2,
                Part("Video on all four lanes", Lanes(video, video, video, video, usb2), "Most picture, but other devices only get USB 2.0."),
                Part("Video on two lanes", Lanes(video, video, usb3, usb3, usb2), "Half the lanes for video, USB 3 stays for devices.")),
            Lead("More screens on one cable (MST):", "one DisplayPort link is split to several screens. Windows can extend the desktop this way. macOS does not."),
        ];
    }

    private static IEnumerable<Control> DisplayLink() =>
    [
        Table("*,2*,2*",
            ["", "DisplayPort Alt Mode", "DisplayLink"],
            ["How the picture travels", "Real video signal on the cable lanes", "Compressed and sent as USB data"],
            ["Software", "Built in", "Driver needed. On Mac it also needs the Screen Recording permission"],
            ["Downside", "Limited by what the computer can drive", "Protected video may not show"],
            ["Good for", "Normal screens", "More screens than the computer can drive itself"]),
        Lead("Two screens on one cable with a Mac:", "macOS does not extend the desktop over MST. A DisplayLink dock can give two screens on one cable, also on an M1 or M2 MacBook Air, which drives only one external screen itself. Macs whose chip drives two can use Thunderbolt for both on one cable."),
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

    private static Rectangle Line() => new() { Width = 2, Height = 16, Fill = Brushes.Gray, HorizontalAlignment = HorizontalAlignment.Center };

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
                Part("Dock without USB4 or Thunderbolt", Lanes(hub3, hub, ("Video, network and other ports", Ground)), "Hubs plus extra ports. Video takes fixed lanes of the cable."),
                Part("USB4 hub or dock", Lanes(("USB4 router", Router), hub3, hub, ("PCIe switch", Ground)), "The USB4 router shares the link between USB, video and PCIe as needed.")),
            Table("*,*,*,*",
                ["", "Regular USB hub", "Dock without USB4 or Thunderbolt", "USB4 hub or dock"],
                ["USB4 router", "No", "No", "Yes"],
                ["Sharing the cable", "USB only", "Fixed lanes when video uses Alt Mode", "Moves to whoever needs it"],
                ["Counts as a USB tier", "Yes", "Yes, every hub inside it", "Yes, its USB 3 and USB 2.0 hubs"],
                ["Chain limit", "7 USB tiers (at most 5 hubs)", "7 USB tiers (at most 5 hubs)", "7 USB tiers, and at most 5 USB4 routers below the computer's"]),
            Text("Some computers use a hub of their own: M-series Macs use one. A measured M1 Max reports a limit of 6 tiers instead of 7."),
            Text("How a USB4 setup connects", "title"),
            computer,
            Line(),
            dock,
            Line(),
            Parts(3, Node("Screen", "from a DisplayPort tunnel", Extra), Node("USB drive", "over a USB 3 tunnel", Fast), Node("Another USB4 hub", "USB4 router", Usb2)),
            Lead("USB4 router:", "the part that manages and routes traffic. The computer has the host USB4 router at the top; each USB4 hub and device below has its own."),
            Lead("Tunnels:", "USB 3, DisplayPort and PCIe share one link, and the bandwidth is shared as needed. USB 2.0 runs beside them on its own wires."),
            Lead("USB4 hubs:", "one has a USB4 router, a USB 3 hub, a USB 2.0 hub and a PCIe switch. It must also work with USB 3.2 and USB 2.0 devices."),
        ];
    }

    private static IEnumerable<Control> CableTypes(Control see) =>
    [
        Parts(3,
            Part("Plain twisted pair", Text("What the USB 2.0 wires in a USB-C cable typically are: unshielded."), null),
            Part("Shielded or twin-axial pairs", Text("One of the ways the fast wires are built. Keep to the lengths above."), null),
            Part("Micro coax", Text("Another way to build the fast wires: each has its own shield, so no extra drain wire is needed."), null)),
        Text("Thicker wire loses less signal but makes a stiffer cable."),
        see,
    ];
}
