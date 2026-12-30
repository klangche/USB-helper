using System.Text.RegularExpressions;
using UsbHelper.Core.Detection;

namespace UsbHelper.Detection.Windows;

/// <summary>Turns raw Windows USB data into the operating-system-neutral tree.</summary>
internal static class UsbTreeBuilder
{
    // USB_CONNECTION_STATUS values from usbioctl.h.
    private const int NoDeviceConnected = 0;

    public static IReadOnlyList<UsbNode> Build(IReadOnlyList<RawController> controllers) =>
        controllers.Select(Controller).ToList();

    /// <summary>
    /// A hub read again on its own. Its vendor and product id, and its name when it has no device node of its own,
    /// came from the port above it, so they are kept from <paramref name="old"/>.
    /// </summary>
    public static UsbNode BuildHub(RawHub hub, UsbNode old) =>
        hub.Node is { NoBusReportedName: false } named
            ? Hub(hub, null, old.Id) with { Name = named.Name, VendorId = old.VendorId, ProductId = old.ProductId }
            : Hub(hub, null, old.Id) with { Name = old.Name, SystemName = old.SystemName, ListName = old.ListName, VendorId = old.VendorId, ProductId = old.ProductId };

    private static UsbNode Controller(RawController controller)
    {
        var id = controller.Node.InstanceId;
        UsbNode[] children = controller.RootHub == null ? [] : [Hub(controller.RootHub, null, id + "|roothub")];
        var node = new UsbNode(id, UsbNodeKind.Controller, controller.Node.Name, children)
        {
            Problem = DeviceProblem(controller.Node.ProblemCode)
                ?? (controller.Error == null ? null : $"Could not read the root hub: {controller.Error}"),
            Usb4Routers = controller.Usb4Routers,
            Usb4Link = controller.Usb4Link,
            Usb4Rate = controller.Usb4Rate,
        };
        var (vendor, device) = PciIds(id);
        return DeviceNames.FromPciList(node, vendor, device);
    }

    /// <summary>The PCI vendor and device id of a controller from its instance id (<c>PCI\VEN_8086&amp;DEV_A0ED\…</c>, #645); nulls otherwise.</summary>
    internal static (int? Vendor, int? Device) PciIds(string instanceId) =>
        Regex.Match(instanceId, @"^PCI\\VEN_([0-9A-F]{4})&DEV_([0-9A-F]{4})", RegexOptions.IgnoreCase) is { Success: true } match
            ? (Convert.ToInt32(match.Groups[1].Value, 16), Convert.ToInt32(match.Groups[2].Value, 16))
            : (null, null);

    private static UsbNode Hub(RawHub hub, RawDevNode? portDevice, string fallbackId)
    {
        var node = hub.Node ?? portDevice;
        var id = node?.InstanceId ?? fallbackId;
        return new UsbNode(id, UsbNodeKind.Hub, node?.Name ?? "USB hub", hub.Ports.Select(port => Port(port, id)).ToList())
        {
            Problem = DeviceProblem(node?.ProblemCode) ?? (hub.Error == null ? null : $"Could not read the hub: {hub.Error}"),
            ContainerId = node?.ContainerId,
            PhysicalLocation = node?.PhysicalLocation,
            InLocalMachine = node?.InLocalMachine,
        };
    }

    private static UsbNode Port(RawPort port, string hubId)
    {
        var id = $"{hubId}|port{port.Number}";
        UsbNode[] children = port.ConnectionStatus == NoDeviceConnected ? []
            : port.IsHub && port.Hub != null ? [WithIds(Hub(port.Hub, port.Device, id + "|device"), port, port.Hub.Node ?? port.Device)]
            : [Device(port, id + "|device")];
        return new UsbNode(id, UsbNodeKind.Port, $"Port {port.Number}", children)
        {
            PortNumber = port.Number,
            UserConnectable = port.UserConnectable,
            UsbC = port.UsbC,
            Bus = port.Bus,
            // The companion's hub id is its instance id, as for every hub with a device node (#193).
            CompanionPortId = port.CompanionPortNumber is { } number && port.CompanionHubName is { } hubName
                ? $"{HubName.ToInstanceId(hubName).ToUpperInvariant()}|port{number}"
                : null,
            Problem = port.Error == null ? ConnectionProblem(port.ConnectionStatus) : $"Could not read the port: {port.Error}",
            FaultReason = port.Error == null ? ConnectionReason(port.ConnectionStatus) : null,
        };
    }

    private static UsbNode Device(RawPort port, string fallbackId) =>
        WithIds(new UsbNode(
            port.Device?.InstanceId ?? fallbackId,
            port.IsHub ? UsbNodeKind.Hub : UsbNodeKind.Device,
            port.Device?.Name ?? "Unknown USB device",
            [])
        {
            Problem = DeviceProblem(port.Device?.ProblemCode),
            FaultReason = DeviceReason(port.Device?.ProblemCode),
            ContainerId = port.Device?.ContainerId,
            PhysicalLocation = port.Device?.PhysicalLocation,
            InLocalMachine = port.Device?.InLocalMachine,
            DeviceKind = port.IsHub ? null : UsbDeviceKinds.FromInterfaceClasses(port.InterfaceClasses),
            HidOnly = port.IsHub ? null : UsbDeviceKinds.HidOnly(port.InterfaceClasses),
            Audio = port.IsHub ? null : port.Audio,
        }, port, port.Device);

    // A failed enumeration leaves the descriptor empty; 0000:0000 is not a real vendor and product. A hub or device that
    // reports no product name of its own is named from the public USB ID list (#591), as on macOS.
    private static UsbNode WithIds(UsbNode node, RawPort port, RawDevNode? named)
    {
        var withIds = (port.VendorId == 0 && port.ProductId == 0 ? node : node with { VendorId = port.VendorId, ProductId = port.ProductId }) with { LinkSpeed = port.LinkSpeed };
        return named is { NoBusReportedName: false } ? withIds : DeviceNames.FromList(withIds);
    }

    // The reasons both systems can tell (#595): a failed enumeration and an overcurrent port.
    private static FaultReason? ConnectionReason(int status) => status switch
    {
        2 => FaultReason.NotRecognized,
        4 => FaultReason.Overcurrent,
        _ => null,
    };

    // Problem code 43: the device reported a problem, which for a USB device is a failed descriptor request.
    private static FaultReason? DeviceReason(int? code) => code == 43 ? FaultReason.NotRecognized : null;

    private static string? ConnectionProblem(int status) => status switch
    {
        0 or 1 => null, // no device, device connected
        2 => FaultReasons.Text(FaultReason.NotRecognized),
        3 => "The port reports a general failure.",
        4 => FaultReasons.Text(FaultReason.Overcurrent),
        5 => "Not enough power for the device.",
        6 => "Windows reports not enough bandwidth for the device.",
        7 => "Hubs are nested too deeply.",
        8 => "The device is connected to a legacy hub.",
        9 or 10 => null, // enumerating, being reset: transient
        _ => $"Unknown connection status {status}.",
    };

    private static string? DeviceProblem(int? code) => code switch
    {
        null => null,
        10 => "Windows cannot start this device (code 10).",
        22 => "The device is disabled (code 22).",
        28 => "The drivers for this device are not installed (code 28).",
        43 => FaultReasons.Text(FaultReason.NotRecognized),
        _ => $"Windows reports a problem with this device (code {code}).",
    };
}
