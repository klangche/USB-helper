using UsbHelper.Core.Detection;

namespace UsbHelper.Detection.Windows;

/// <summary>A device node from SetupAPI.</summary>
/// <param name="ProblemCode">Windows device problem code (CM_PROB_*), or null when the device has no problem.</param>
internal sealed record RawDevNode(string InstanceId, string Name, int? ProblemCode)
{
    /// <summary>DEVPKEY_Device_ContainerId, or null when Windows gives none (#143).</summary>
    public Guid? ContainerId { get; init; }

    /// <summary>DEVPKEY_Device_PhysicalDeviceLocation as hex, or null when Windows gives none (#342).</summary>
    public string? PhysicalLocation { get; init; }

    /// <summary>DEVPKEY_Device_InLocalMachineContainer, or null when Windows gives none (#330).</summary>
    public bool? InLocalMachine { get; init; }

    /// <summary>True when the device reports no product name, so <see cref="Name"/> is Windows' own ("Generic USB Hub", #591).</summary>
    public bool NoBusReportedName { get; init; }

    /// <summary>SPDRP_COMPATIBLEIDS, empty when Windows gives none (#274).</summary>
    public IReadOnlyList<string> CompatibleIds { get; init; } = [];
}

/// <param name="Error">Why the root hub could not be read, or null.</param>
internal sealed record RawController(RawDevNode Node, RawHub? RootHub, string? Error)
{
    /// <summary>The deepest USB4 device router on this controller's USB4 link (#332); null when none is linked.</summary>
    public int? Usb4Routers { get; init; }

    /// <summary>The linked routers' names, for the log.</summary>
    public string? Usb4Link { get; init; }

    /// <summary>The rate of the link to the nearest router (#578); null when not known.</summary>
    public UsbHelper.Core.Detection.Usb4LinkRate? Usb4Rate { get; init; }
}

/// <param name="Node">The hub's device node, or null when it was not found.</param>
/// <param name="Error">Why the hub could not be read, or null.</param>
internal sealed record RawHub(RawDevNode? Node, IReadOnlyList<RawPort> Ports, string? Error);

/// <summary>One hub port, from IOCTL_USB_GET_NODE_CONNECTION_INFORMATION_EX.</summary>
/// <param name="ConnectionStatus">USB_CONNECTION_STATUS value.</param>
/// <param name="Device">Device node of the connected device, or null when none or not found.</param>
/// <param name="Hub">The connected hub's ports, when the device is a hub.</param>
internal sealed record RawPort(
    int Number,
    int ConnectionStatus,
    bool IsHub,
    ushort VendorId,
    ushort ProductId,
    RawDevNode? Device,
    RawHub? Hub)
{
    /// <summary>Why the port could not be read, or null.</summary>
    public string? Error { get; init; }

    /// <summary>From IOCTL_USB_GET_PORT_CONNECTOR_PROPERTIES, or null when Windows does not say.</summary>
    public bool? UserConnectable { get; init; }

    /// <summary>Whether the port is USB-C, from IOCTL_USB_GET_PORT_CONNECTOR_PROPERTIES, or null when Windows does not say.</summary>
    public bool? UsbC { get; init; }

    /// <summary>The bus, from IOCTL_USB_GET_NODE_CONNECTION_INFORMATION_EX_V2, or null when Windows does not say (#193).</summary>
    public UsbBus? Bus { get; init; }

    /// <summary>The connected device's link speed (#524), or null when none is connected or Windows does not say.</summary>
    public UsbLinkSpeed? LinkSpeed { get; init; }

    /// <summary>The companion port's number, from IOCTL_USB_GET_PORT_CONNECTOR_PROPERTIES, or null when there is none.</summary>
    public int? CompanionPortNumber { get; init; }

    /// <summary>The companion port's hub, as a symbolic link name, or null when there is none.</summary>
    public string? CompanionHubName { get; init; }

    /// <summary>
    /// The bInterfaceClass of every interface in the connected device's configuration descriptor, or null when Windows
    /// did not return it (#274).
    /// </summary>
    public IReadOnlyList<int>? InterfaceClasses { get; init; }

    /// <summary>An audio device's directions, from its configuration descriptor; null when not read.</summary>
    public Core.Detection.AudioDirections? Audio { get; init; }
}
