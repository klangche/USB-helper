using UsbHelper.Core.Detection;

namespace UsbHelper.App;

/// <summary>
/// The setup in the README pictures (<c>--example</c>): the same made-up devices on every system, as the CI machines have almost
/// nothing plugged in. Generic names, no brands. The app judges it like any other tree.
/// </summary>
internal static class ScreenshotExample
{
    private static UsbNode Port(string id, int number, UsbNode? child = null, bool connectable = false) =>
        new(id, UsbNodeKind.Port, $"Port {number}", child == null ? [] : [child])
        {
            PortNumber = number,
            Bus = UsbBus.Usb3,
            UserConnectable = connectable ? true : null,
            UsbC = connectable ? true : null,
        };

    private static UsbNode Device(string id, string name, UsbDeviceKind kind) =>
        new(id, UsbNodeKind.Device, name, []) { DeviceKind = kind };

    private static UsbNode Hub(string id, string name, params UsbNode[] ports) => new(id, UsbNodeKind.Hub, name, ports);

    /// <summary>A USB-C dock with a camera and a second hub; the hub carries a speaker, a headset and a keyboard.</summary>
    public static IReadOnlyList<UsbNode> Tree() =>
    [
        new("C1", UsbNodeKind.Controller, "USB 3 controller",
        [
            Hub("C1/ROOT", "Root hub",
                Port("C1/P1", 1, Hub("C1/DOCK", "Example dock",
                    Port("C1/D1", 1, Device("C1/CAM", "Example camera", UsbDeviceKind.Camera)),
                    Port("C1/D2", 2, Hub("C1/HUB", "Example hub",
                        Port("C1/H1", 1, Device("C1/SPK", "Example speaker", UsbDeviceKind.Audio)),
                        Port("C1/H2", 2, Device("C1/HEAD", "Example headset", UsbDeviceKind.Audio)),
                        Port("C1/H3", 3, Device("C1/KEY", "Example keyboard", UsbDeviceKind.Neither))))), connectable: true)),
        ]),
    ];
}
