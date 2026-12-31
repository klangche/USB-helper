using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using UsbHelper.Core.Detection;
using UsbHelper.Core.Diagnostics;

namespace UsbHelper.Core.Export;

/// <summary>A finding as exported: its kind, what it is about and why.</summary>
public sealed record SetupFinding(FactKind Kind, string Subject, string Message);

/// <summary>One checked profile's result; <see cref="Profile"/> is null when no profile was checked.</summary>
public sealed record SetupResult(string? Profile, string Label, ConnectionStatus Overall, IReadOnlyList<SetupFinding> Findings);

/// <summary>
/// <c>setup.json</c> of a full setup export (#135): everything the app detected and found, readable, and loadable again
/// as test input. Ids are positions in the tree (see <see cref="Anonymize"/>), so no serial number is exported.
/// </summary>
/// <param name="CheckedProfiles">The ids of the checked platform and computer profiles.</param>
/// <param name="Marks">
/// The user's active-cable marks per port id (see <see cref="Topology.TopologyCounts"/>), each as
/// <c>{"hubs": 2, "tiers": 2}</c> (#307). An older file's plain number N is read as +N hubs (N hubs and N tiers).
/// </param>
/// <param name="Displays">The active monitors; null when they could not be read.</param>
public sealed record SetupFile(
    string AppVersion,
    DateOnly Date,
    ComputerIdentity Computer,
    IReadOnlyList<string> CheckedProfiles,
    IReadOnlyList<UsbNode> Controllers,
    IReadOnlyDictionary<string, Topology.CableMark> Marks,
    IReadOnlyList<DisplayMonitor>? Displays,
    IReadOnlyList<SetupResult> Results)
{
    /// <summary>Raised when the file's layout changes in a way older readers cannot follow.</summary>
    public const int CurrentFormat = 1;

    [JsonPropertyOrder(-1)]
    public int FormatVersion { get; init; } = CurrentFormat;

    // #230: optional, left out when null; older readers ignore them, so the format stays 1. The same holds for a
    // device's kind in the tree (#274, UsbNode.DeviceKind) and an audio device's directions (UsbNode.Audio).

    /// <summary>The company name from the branding; null while branding is locked or no name is set.</summary>
    [JsonPropertyOrder(-1)]
    public string? CompanyName { get; init; }

    /// <summary>The room or system name the user typed; null when none.</summary>
    [JsonPropertyOrder(-1)]
    public string? RoomName { get; init; }

    /// <summary>The email the extra features are unlocked for (personal data, at the owner's request); null while locked.</summary>
    [JsonPropertyOrder(-1)]
    public string? LicensedTo { get; init; }

    /// <summary>The tree as text (tree.txt), when the export is one JSON file (owner 2026-12-17); null otherwise. Not read back.</summary>
    [JsonPropertyOrder(98)]
    public string? Tree { get; init; }

    /// <summary>The log as text (log.txt), when the export is one JSON file (owner 2026-12-17); null otherwise. Not read back.</summary>
    [JsonPropertyOrder(99)]
    public string? Log { get; init; }

    /// <summary>The database in use (#389), for example "Database v4 · 2026-11-24 (abc1234)"; null in older files.</summary>
    [JsonPropertyOrder(-1)]
    public string? Database { get; init; }

    /// <summary>
    /// The philosophy that judged the setup, with its file and sign-off (#389), for example
    /// "Ochno · ochno-2026-11-24.yaml · signed off 2026-11-24 by Johan Niininen (Ochno)"; null in older files.
    /// </summary>
    [JsonPropertyOrder(-1)]
    public string? Philosophy { get; init; }

    /// <summary>
    /// The database profile this computer was judged with (#538): its id and its last file, for example
    /// "asus-rog-strix-g713rw (computers/asus/rog-strix-g713rw.yaml)"; null when the database knows neither the computer nor its system.
    /// </summary>
    [JsonPropertyOrder(-1)]
    public string? ComputerProfile { get; init; }

    /// <summary>
    /// The operating system the setup was recorded on, with its version (#523), for example "macOS 27.2.0" or "Windows
    /// 10.0.26100", so a difference between two files can be traced to the system that reported it; null in older files.
    /// </summary>
    [JsonPropertyOrder(-1)]
    public string? HostOs { get; init; }

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        // Plain characters such as "&" and "'": the file is read by people, never embedded in a web page.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower), new HexIdConverter(), new CableMarkConverter() },
    };

    // A mark as {"hubs": 2, "tiers": 2} (#307), an active cable also with {"metres": 10, "bus": "usb2"} (#331). Before #307 a mark was one number N; it is read as +N hubs (N hubs and
    // N tiers). The format stays 1, as this app reads both forms.
    private sealed class CableMarkConverter : JsonConverter<Topology.CableMark>
    {
        public override Topology.CableMark Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Number)
            {
                return Topology.CableMark.OfHubs(reader.GetInt32());
            }
            using var mark = JsonDocument.ParseValue(ref reader);
            int Field(string name) => mark.RootElement.TryGetProperty(name, out var value) ? value.GetInt32() : 0;
            // An active cable's length and bus (#331); a mark without them is read as before.
            var metres = mark.RootElement.TryGetProperty("metres", out var length) ? length.GetDouble() : (double?)null;
            Detection.UsbBus? bus = metres != null && mark.RootElement.TryGetProperty("bus", out var busValue)
                ? busValue.GetString() == "usb3" ? Detection.UsbBus.Usb3 : Detection.UsbBus.Usb2
                : null;
            string? Text(string name) => mark.RootElement.TryGetProperty(name, out var value) ? value.GetString() : null;
            // The cable's type, model and whether it is the host cable (#372); a mark without them is read as before.
            return new Topology.CableMark(Field("hubs"), Field("tiers"))
            {
                Metres = metres,
                Bus = bus,
                Kind = Text("kind"),
                Model = Text("model"),
                Host = mark.RootElement.TryGetProperty("host", out var host) && host.GetBoolean(),
            };
        }

        public override void Write(Utf8JsonWriter writer, Topology.CableMark value, JsonSerializerOptions options)
        {
            writer.WriteStartObject();
            writer.WriteNumber("hubs", value.Hubs);
            writer.WriteNumber("tiers", value.Tiers);
            if (value.Metres is { } metres)
            {
                writer.WriteNumber("metres", metres);
                writer.WriteString("bus", value.Bus == Detection.UsbBus.Usb3 ? "usb3" : "usb2");
            }
            if (value.Kind != null)
            {
                writer.WriteString("kind", value.Kind);
            }
            if (value.Model != null)
            {
                writer.WriteString("model", value.Model);
            }
            if (value.Host)
            {
                writer.WriteBoolean("host", true);
            }
            writer.WriteEndObject();
        }
    }

    // Vendor and product ids as four hex digits ("046D"), as Windows and usb.ids show them.
    private sealed class HexIdConverter : JsonConverter<ushort>
    {
        public override ushort Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            ushort.Parse(reader.GetString() ?? "", NumberStyles.HexNumber, CultureInfo.InvariantCulture);

        public override void Write(Utf8JsonWriter writer, ushort value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value.ToString("X4", CultureInfo.InvariantCulture));
    }

    public string ToJson() => JsonSerializer.Serialize(this, Options);

    /// <exception cref="JsonException">The text is not a setup file.</exception>
    /// <exception cref="NotSupportedException">The file has a newer format than this app reads.</exception>
    public static SetupFile FromJson(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        // The full report JSON (format 2) carries the setup file under "setup".
        if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("setup", out var inner) && inner.ValueKind == JsonValueKind.Object)
        {
            return FromJson(inner.GetRawText());
        }
        var format = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("format_version", out var value)
            && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : 0;
        if (format != CurrentFormat)
        {
            throw new NotSupportedException($"The setup file has format version {format}, which is not supported; this app reads {CurrentFormat}.");
        }
        return JsonSerializer.Deserialize<SetupFile>(json, Options) ?? throw new JsonException("The setup file is empty.");
    }

    /// <summary>
    /// The tree with every id replaced by its position ("1/1/2": controller 1, its first child, that child's second
    /// child), and the marks and companion port ids moved to the new port ids. Windows ids are device paths, which can hold serial numbers. A
    /// placeholder for a hub or device Windows could not identify keeps its form: its port's id, then "|device".
    /// </summary>
    public static (IReadOnlyList<UsbNode> Tree, IReadOnlyDictionary<string, Topology.CableMark> Marks) Anonymize(
        IReadOnlyList<UsbNode> tree, IReadOnlyDictionary<string, Topology.CableMark> marks)
    {
        var ids = new Dictionary<string, string>();
        var renamed = tree.Select((controller, i) => Renamed(controller, null, null, (i + 1).ToString(CultureInfo.InvariantCulture), ids)).ToList();
        // A companion port id (#193) is a hub id too: it gets the companion's new id, or is dropped when the companion
        // is not in the tree, so no original id is exported.
        UsbNode Companions(UsbNode node) => node with
        {
            CompanionPortId = node.CompanionPortId is { } companion ? ids.GetValueOrDefault(companion) : null,
            Children = [.. node.Children.Select(Companions)],
        };
        var anonymous = renamed.Select(Companions).ToList();
        return (anonymous, marks.Where(mark => ids.ContainsKey(mark.Key)).ToDictionary(mark => ids[mark.Key], mark => mark.Value));
    }

    /// <summary>
    /// The tree and monitors with every container id (#143) replaced by a numbered one (…-000000000001), equal where the
    /// originals were equal, so a monitor still links to the same USB node. The computer's own well-known container id
    /// is kept.
    /// </summary>
    public static (IReadOnlyList<UsbNode> Tree, IReadOnlyList<DisplayMonitor>? Monitors) AnonymizeContainers(
        IReadOnlyList<UsbNode> tree, IReadOnlyList<DisplayMonitor>? monitors)
    {
        var numbers = new Dictionary<Guid, Guid>();
        Guid? Replaced(Guid? id) => id is not { } value || value == MonitorPlacement.ThisComputer ? id
            : numbers.TryGetValue(value, out var known) ? known
            : numbers[value] = new Guid($"00000000-0000-0000-0000-{numbers.Count + 1:D12}");
        UsbNode Renamed(UsbNode node) => node with { ContainerId = Replaced(node.ContainerId), Children = [.. node.Children.Select(Renamed)] };
        var renamed = tree.Select(Renamed).ToList();
        return (renamed, monitors?.Select(monitor => monitor with { ContainerId = Replaced(monitor.ContainerId) }).ToList());
    }

    // portId and newPortId: the port this node is on, if any.
    private static UsbNode Renamed(UsbNode node, string? portId, string? newPortId, string position, Dictionary<string, string> ids)
    {
        var id = portId != null && node.Id.StartsWith(portId + "|", StringComparison.Ordinal) ? newPortId + "|device" : position;
        ids[node.Id] = id;
        var isPort = node.Kind == UsbNodeKind.Port;
        return node with
        {
            Id = id,
            Children = [.. node.Children.Select((child, i) => Renamed(child, isPort ? node.Id : null, isPort ? id : null, $"{id}/{i + 1}", ids))],
        };
    }
}
