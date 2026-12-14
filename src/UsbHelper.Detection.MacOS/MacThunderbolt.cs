using System.Text.Json;
using UsbHelper.Core.Detection;

namespace UsbHelper.Detection.MacOS;

/// <summary>One Thunderbolt/USB4 bus of the Mac with its receptacle, as System Information shows it (#158).</summary>
/// <param name="Name">The bus, for example <c>thunderboltusb4_bus_1</c>.</param>
/// <param name="ReceptacleId">The receptacle number the system gives, or null when unknown.</param>
/// <param name="Status">The raw receptacle status, for example <c>receptacle_no_devices_connected</c>.</param>
/// <param name="SpeedLabel">The port's capability text, for example "Up to 40 Gb/s". Not a measured speed.</param>
/// <param name="Connected">False when the system reports no device, true when devices are listed, else null.</param>
/// <param name="Devices">The names of the attached Thunderbolt/USB4 devices. They are not USB hubs.</param>
/// <param name="RouterDepth">
/// The deepest USB4/Thunderbolt device router on the bus (#332): 1 for a dock on the Mac's port, 2 for one behind it, 0
/// for none. Each listed device is a router, one level of <c>_items</c> deeper than the one it hangs on.
/// </param>
public sealed record ThunderboltBus(string Name, string? ReceptacleId, string? Status, string? SpeedLabel, bool? Connected, IReadOnlyList<string> Devices,
    int RouterDepth = 0)
{
    /// <summary>
    /// N in <c>thunderboltusb4_bus_N</c>, the name on Apple silicon; null for any other name (an Intel Mac's
    /// <c>thunderbolt_bus_N</c>), whose link to a USB controller has not been seen, so its routers stay "not measured".
    /// </summary>
    public int? Index => Name.StartsWith(Usb4BusPrefix, StringComparison.Ordinal) && int.TryParse(Name.AsSpan(Usb4BusPrefix.Length), out var index)
        ? index
        : null;

    private const string Usb4BusPrefix = "thunderboltusb4_bus_";
}

/// <summary>
/// One <c>IOThunderboltPort</c> of the Mac's own Thunderbolt switch (#579), as the IORegistry gives it. <paramref name="Socket"/> is the
/// receptacle ("Socket ID", the same number as the receptacle id of a <see cref="ThunderboltBus"/>); a port of a
/// dock's switch has none and is not read.
/// </summary>
/// <param name="Speed">"Current Link Speed": the lane's generation as a code, 8 = 10 Gbps, 4 = 20, 2 = 40 (the codes of Windows' property 20).</param>
/// <param name="Width">"Current Link Width": lanes, 1 or 2.</param>
/// <param name="Bandwidth">"Link Bandwidth", in units of 100 Mbps: 400 is 40 Gbps.</param>
internal sealed record ThunderboltPortLink(string Socket, long? Speed, long? Width, long? Bandwidth);

/// <summary>Parses <c>system_profiler -json SPThunderboltDataType</c>. Missing keys mean unknown; serials and UIDs are never read.</summary>
internal static class MacThunderbolt
{
    /// <summary>
    /// The rate of the link between a Mac's receptacle and the one router on it (#579), from that receptacle's port with
    /// the most bandwidth; null (never a guess) when the bus is not connected to exactly one router, no port is read, a value
    /// is not one USB4 defines, or the three readings disagree. The Mac's idle ports also read a lane speed and width, so
    /// nothing is read unless the bus is connected.
    /// </summary>
    public static Usb4LinkRate? LinkRate(ThunderboltBus bus, IReadOnlyList<ThunderboltPortLink>? links)
    {
        if (bus is not { Connected: true, RouterDepth: 1, Devices.Count: 1, ReceptacleId: { } receptacle } || links == null)
        {
            return null;
        }
        var link = links.Where(each => each.Socket == receptacle).MaxBy(each => each.Bandwidth ?? 0);
        int? laneGbps = link?.Speed switch { 8 => 10, 4 => 20, 2 => 40, _ => null };
        var rate = Usb4LinkRate.Create(laneGbps, (int?)link?.Width, asymmetric: false);
        return rate != null && link!.Bandwidth == rate.Lanes * rate.LaneGbps * 10 ? rate : null;
    }

    private const string NoDevices = "receptacle_no_devices_connected";

    public static IReadOnlyList<ThunderboltBus> Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var buses = new List<ThunderboltBus>();
        foreach (var bus in MacDisplays.Items(document.RootElement, "SPThunderboltDataType"))
        {
            var receptacle = bus.EnumerateObject()
                .Where(property => property.Name.StartsWith("receptacle_", StringComparison.Ordinal) && property.Value.ValueKind == JsonValueKind.Object)
                .Select(property => property.Value)
                .FirstOrDefault();
            var status = MacDisplays.String(receptacle, "receptacle_status_key");
            var devices = Devices(bus).ToList();
            buses.Add(new ThunderboltBus(
                MacDisplays.String(bus, "_name") ?? "unnamed",
                MacDisplays.String(receptacle, "receptacle_id_key"),
                status,
                MacDisplays.String(receptacle, "current_speed_key"),
                devices.Count > 0 ? true : status == NoDevices ? false : null,
                devices,
                Depth(bus)));
        }
        return buses;
    }

    // The deepest level of _items below the bus: each level is one router further from the Mac.
    private static int Depth(JsonElement parent) =>
        MacDisplays.Items(parent, "_items").Select(item => 1 + Depth(item)).DefaultIfEmpty(0).Max();

    private static IEnumerable<string> Devices(JsonElement parent) =>
        MacDisplays.Items(parent, "_items").SelectMany(item =>
            ((MacDisplays.String(item, "_name") ?? MacDisplays.String(item, "device_name_key")) is { } name ? [name] : Enumerable.Empty<string>())
                .Concat(Devices(item)));
}
