using Avalonia.Controls;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace UsbHelper.App.Standards;

public sealed record StandardsSection(string Group, string Name, string Title, IReadOnlyList<(string Text, Uri Url)> Sources, IReadOnlyList<StandardsBlock> Blocks);

public abstract record StandardsBlock;
public sealed record ParagraphBlock(string Text) : StandardsBlock;
public sealed record HeadingBlock(string Text) : StandardsBlock;
public sealed record LeadBlock(string Lead, string Text) : StandardsBlock;
public sealed record TableContent(string Columns, IReadOnlyList<string[]> Rows) : StandardsBlock;
public sealed record LegendBlock(IReadOnlyList<(string Text, string Colour)> Items) : StandardsBlock;
public sealed record PartsBlock(int PerRow, IReadOnlyList<StandardsPart> Parts) : StandardsBlock;
public sealed record TreeNode(string Title, string Sub, string Colour);
public sealed record TreeBlock(TreeNode Top, TreeNode Middle, IReadOnlyList<TreeNode> Below) : StandardsBlock;
public sealed record LinkBlock(string Text, Uri Url) : StandardsBlock;
public sealed record GoToBlock(string Text, string Section) : StandardsBlock;

public sealed record StandardsPart(string Title, StandardsDrawing? Drawing, string? Note);

public abstract record StandardsDrawing;
public sealed record PictureDrawing(string Name, double Width) : StandardsDrawing;
public sealed record LanesDrawing(IReadOnlyList<(string Text, string Colour)> Lanes, bool Cable) : StandardsDrawing;
public sealed record UsbCDrawing(string Kind, IReadOnlyList<string> OpenPins) : StandardsDrawing;
public sealed record SocketDrawing(bool Turned) : StandardsDrawing;
public sealed record UsbADrawing(bool Data, bool SuperSpeed) : StandardsDrawing;

/// <summary>
/// What the USB standards page says (owner 2026-12-27): one file, <c>standards/usb-standards.yaml</c> on the database
/// branch, and its pictures. The page and its PDF are built from it. The build copies it into the app; a newer one is
/// downloaded as the database is (<see cref="Update.StandardsUpdate"/>). Anything the app cannot draw, a misspelt key or
/// a section without a source is an error, so half a page is never shown.
/// </summary>
public sealed class StandardsContent
{
    public const string FileName = "usb-standards.yaml";
    public const string Folder = "standards";

    /// <summary>The colour names a legend, a lane or a box may use.</summary>
    public static readonly IReadOnlyList<string> Colours = ["power", "ground", "setup", "usb2", "usb3", "extra", "router"];

    private StandardsContent(IReadOnlyList<StandardsSection> sections, IReadOnlyDictionary<string, byte[]> files)
    {
        Sections = sections;
        Files = files;
    }

    public IReadOnlyList<StandardsSection> Sections { get; }

    /// <summary>The files it was read from, by their path inside <c>standards/</c>.</summary>
    public IReadOnlyDictionary<string, byte[]> Files { get; }

    private static StandardsContent? current;

    /// <summary>Another page became <see cref="Current"/>; an open page fills itself again.</summary>
    public static event Action? Changed;

    /// <summary>What the page shows: the built-in copy, or a newer downloaded one.</summary>
    public static StandardsContent Current
    {
        get => current ??= Embedded();
        set
        {
            current = value;
            Changed?.Invoke();
        }
    }

    public byte[] Picture(string name) => Files[$"pictures/{name}.webp"];

    /// <summary>The copy built into the app.</summary>
    public static StandardsContent Embedded()
    {
        var assembly = typeof(StandardsContent).Assembly;
        var files = new Dictionary<string, byte[]>();
        foreach (var name in assembly.GetManifestResourceNames().Where(name => name.StartsWith(Folder + "/", StringComparison.Ordinal)))
        {
            using var stream = assembly.GetManifestResourceStream(name)!;
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            files[name[(Folder.Length + 1)..]] = bytes.ToArray();
        }
        return Read(files);
    }

    /// <exception cref="InvalidDataException">The file is not something this app can show in full.</exception>
    public static StandardsContent Read(IReadOnlyDictionary<string, byte[]> files)
    {
        if (!files.TryGetValue(FileName, out var bytes))
        {
            throw new InvalidDataException($"{FileName} is missing");
        }
        var yaml = new YamlStream();
        try
        {
            using var reader = new StreamReader(new MemoryStream(bytes));
            yaml.Load(reader);
        }
        catch (YamlException e)
        {
            throw new InvalidDataException($"{FileName}, line {e.Start.Line}: {e.Message}", e);
        }
        if (yaml.Documents.Count != 1)
        {
            throw new InvalidDataException($"{FileName} is empty or holds more than one document");
        }
        var root = Map(yaml.Documents[0].RootNode, "format", "links", "sections");
        if (Required(root, "format", yaml.Documents[0].RootNode) is not YamlScalarNode { Value: "1" } format)
        {
            throw Error(yaml.Documents[0].RootNode, "format must be 1");
        }
        var links = root.TryGetValue("links", out var named)
            ? Pairs(named).ToDictionary(pair => pair.Key, pair => Link(Text(pair.Value), pair.Value, null))
            : [];
        var sections = List(Required(root, "sections", format)).Select(node => Section(node, links, files)).ToList();
        if (sections.Select(section => section.Name).Distinct().Count() != sections.Count)
        {
            throw new InvalidDataException("two sections have the same name");
        }
        foreach (var jump in sections.SelectMany(section => section.Blocks).OfType<GoToBlock>())
        {
            if (!sections.Any(section => section.Name == jump.Section))
            {
                throw new InvalidDataException($"'go to' names no section: {jump.Section}");
            }
        }
        return new StandardsContent(sections, files);
    }

    private static StandardsSection Section(YamlNode node, Dictionary<string, Uri> links, IReadOnlyDictionary<string, byte[]> files)
    {
        var map = Map(node, "group", "name", "title", "sources", "blocks");
        var sources = Pairs(Required(map, "sources", node)).Select(pair => (pair.Key, Link(Text(pair.Value), pair.Value, links))).ToList();
        return new StandardsSection(
            Text(Required(map, "group", node)), Text(Required(map, "name", node)), Text(Required(map, "title", node)), sources,
            List(Required(map, "blocks", node)).Select(block => Block(block, links, files)).ToList());
    }

    private static StandardsBlock Block(YamlNode node, Dictionary<string, Uri> links, IReadOnlyDictionary<string, byte[]> files)
    {
        var (kind, value) = One(node);
        switch (kind)
        {
            case "text":
                return new ParagraphBlock(Text(value));
            case "heading":
                return new HeadingBlock(Text(value));
            case "lead":
                var (lead, rest) = One(value);
                return new LeadBlock(lead, Text(rest));
            case "table":
                return Table(value);
            case "legend":
                return new LegendBlock(Pairs(value).Select(pair => (pair.Key, Colour(pair.Value))).ToList());
            case "parts":
                var parts = Map(value, "per row", "items");
                return new PartsBlock((int)Number(Required(parts, "per row", value), 1, 6), List(Required(parts, "items", value)).Select(item => Part(item, files)).ToList());
            case "tree":
                var tree = Map(value, "top", "middle", "below");
                var below = List(Required(tree, "below", value)).Select(Below).ToList();
                if (below.Count != 3)
                {
                    throw Error(value, "a tree has three boxes below");
                }
                return new TreeBlock(Box(Required(tree, "top", value)), Box(Required(tree, "middle", value)), below);
            case "link":
                var (text, url) = One(value);
                return new LinkBlock(text, Link(Text(url), url, links));
            case "go to":
                var (label, section) = One(value);
                return new GoToBlock(label, Text(section));
            default:
                throw Error(node, $"unknown block '{kind}'");
        }
    }

    private static TreeNode Box(YamlNode node)
    {
        var (title, sub) = One(node);
        return new TreeNode(title, Text(sub), "usb2");
    }

    private static TreeNode Below(YamlNode node)
    {
        var pairs = Pairs(node);
        if (pairs.Count != 2 || pairs[1].Key != "colour")
        {
            throw Error(node, "a box below is 'Title: text' and then 'colour: name'");
        }
        return new TreeNode(pairs[0].Key, Text(pairs[0].Value), Colour(pairs[1].Value));
    }

    private static TableContent Table(YamlNode node)
    {
        var map = Map(node, "columns", "rows");
        var columns = Text(Required(map, "columns", node));
        int count;
        try
        {
            count = new ColumnDefinitions(columns).Count;
        }
        catch (Exception e) when (e is FormatException or ArgumentException)
        {
            throw Error(node, $"columns '{columns}' are not widths such as \"*,2*\"");
        }
        var rows = List(Required(map, "rows", node)).Select(row => List(row).Select(cell => Text(cell, empty: true)).ToArray()).ToList();
        if (rows.Any(row => row.Length != count))
        {
            throw Error(node, $"every row needs {count} cells");
        }
        return new TableContent(columns, rows);
    }

    private static StandardsPart Part(YamlNode node, IReadOnlyDictionary<string, byte[]> files)
    {
        var map = Map(node, "title", "note", "picture", "width", "lanes", "cable lanes", "usb-c plug", "open pins", "plug in socket", "usb-a plug");
        var drawings = new List<StandardsDrawing>();
        if (map.TryGetValue("picture", out var picture))
        {
            var name = Text(picture);
            if (!files.ContainsKey($"pictures/{name}.webp"))
            {
                throw Error(picture, $"there is no picture pictures/{name}.webp");
            }
            drawings.Add(new PictureDrawing(name, Number(Required(map, "width", node), 50, 1000)));
        }
        foreach (var key in new[] { "lanes", "cable lanes" })
        {
            if (map.TryGetValue(key, out var lanes))
            {
                drawings.Add(new LanesDrawing(List(lanes).Select(One).Select(lane => (lane.Key, Colour(lane.Value))).ToList(), key == "cable lanes"));
            }
        }
        if (map.TryGetValue("usb-c plug", out var usbC))
        {
            var open = map.TryGetValue("open pins", out var pins) ? List(pins).Select(pin => Text(pin)).ToList() : [];
            drawings.Add(new UsbCDrawing(Choice(usbC, "power only", "usb 2.0", "full-featured", "every pin"), open));
        }
        if (map.TryGetValue("plug in socket", out var socket))
        {
            drawings.Add(new SocketDrawing(Choice(socket, "one way up", "turned over") == "turned over"));
        }
        if (map.TryGetValue("usb-a plug", out var usbA))
        {
            var kind = Choice(usbA, "charging only", "usb 2.0", "usb 3");
            drawings.Add(new UsbADrawing(kind != "charging only", kind == "usb 3"));
        }
        if (drawings.Count > 1)
        {
            throw Error(node, "one drawing for each box");
        }
        return new StandardsPart(Text(Required(map, "title", node)), drawings.FirstOrDefault(), map.TryGetValue("note", out var note) ? Text(note) : null);
    }

    private static InvalidDataException Error(YamlNode node, string problem) => new($"{FileName}, line {node.Start.Line}: {problem}");

    private static List<(string Key, YamlNode Value)> Pairs(YamlNode node) => node is YamlMappingNode { Children.Count: > 0 } map
        ? map.Children.Select(pair => (Text(pair.Key), pair.Value)).DistinctBy(pair => pair.Item1).ToList() is var pairs && pairs.Count == map.Children.Count
            ? pairs
            : throw Error(node, "the same name twice")
        : throw Error(node, "expected 'name: value' lines");

    private static (string Key, YamlNode Value) One(YamlNode node) =>
        Pairs(node) is [var only] ? only : throw Error(node, "expected one 'name: value'");

    private static Dictionary<string, YamlNode> Map(YamlNode node, params string[] keys)
    {
        var map = Pairs(node).ToDictionary(pair => pair.Key, pair => pair.Value);
        var unknown = map.Keys.FirstOrDefault(key => !keys.Contains(key));
        return unknown == null ? map : throw Error(node, $"unknown key '{unknown}'");
    }

    private static YamlNode Required(Dictionary<string, YamlNode> map, string key, YamlNode where) =>
        map.TryGetValue(key, out var value) ? value : throw Error(where, $"'{key}' is missing");

    private static IList<YamlNode> List(YamlNode node) =>
        node is YamlSequenceNode { Children.Count: > 0 } list ? list.Children : throw Error(node, "expected a list");

    private static string Text(YamlNode node, bool empty = false) =>
        node is YamlScalarNode { Value: { } value } && (empty || value.Length > 0) ? value : throw Error(node, "expected a text");

    private static double Number(YamlNode node, double min, double max) =>
        double.TryParse(Text(node), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var number) && number >= min && number <= max
            ? number
            : throw Error(node, $"expected a number from {min} to {max}");

    private static string Choice(YamlNode node, params string[] choices) =>
        choices.Contains(Text(node)) ? Text(node) : throw Error(node, $"expected one of: {string.Join(", ", choices)}");

    private static string Colour(YamlNode node) => Choice(node, [.. Colours]);

    // A name from 'links', or a full address. Only https: a downloaded file must not open anything else.
    private static Uri Link(string value, YamlNode node, Dictionary<string, Uri>? links) =>
        links != null && links.TryGetValue(value, out var named) ? named
        : Uri.TryCreate(value, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps ? url
        : throw Error(node, $"'{value}' is not an https link or a name under 'links'");
}
