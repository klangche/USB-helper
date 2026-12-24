using UsbHelper.Core.Detection;

namespace UsbHelper.App;

/// <summary>
/// The setup in the README pictures (<c>--example</c>): the same devices on every system, as the CI machines have almost nothing
/// plugged in. A real-life desk: a USB-C dock (the hub layout of an actual dock, a USB 3.2 hub with a USB 3.1 hub behind it), a
/// 4K webcam with microphone, a capture card, a USB audio interface with DSP and a Bluetooth headset transmitter. Nothing
/// personal: no serial numbers, names or other devices. The app judges it like any other tree.
/// </summary>
internal static class ScreenshotExample
{
    private static UsbNode Port(string id, int number, UsbNode? child = null, bool connectable = false, UsbBus bus = UsbBus.Usb3) =>
        new(id, UsbNodeKind.Port, $"Port {number}", child == null ? [] : [child])
        {
            PortNumber = number,
            Bus = bus,
            UserConnectable = connectable ? true : null,
            UsbC = connectable ? true : null,
        };

    private static UsbNode Device(string id, string name, UsbDeviceKind kind) =>
        new(id, UsbNodeKind.Device, name, []) { DeviceKind = kind };

    private static UsbNode Hub(string id, string name, params UsbNode[] ports) => new(id, UsbNodeKind.Hub, name, ports);

    /// <summary>
    /// The dock's USB 3.2 hub carries the webcam, the audio interface and the headset transmitter (all USB 2 devices) and a USB 3.1
    /// hub with the capture card (USB 3) behind it.
    /// </summary>
    public static IReadOnlyList<UsbNode> Tree() =>
    [
        new("C1", UsbNodeKind.Controller, "USB 3 controller",
        [
            Hub("C1/ROOT", "Root hub",
                Port("C1/P1", 1, Hub("C1/DOCK", "USB 3.2 hub",
                    Port("C1/D1", 1, Device("C1/CAM", "Insta360 Link 2 Pro", UsbDeviceKind.CameraAndAudio), bus: UsbBus.Usb2),
                    Port("C1/D2", 2, Hub("C1/HUB", "USB 3.1 hub",
                        Port("C1/H1", 1, Device("C1/CARD", "Cam Link 4K", UsbDeviceKind.Camera)))),
                    Port("C1/D3", 3, Device("C1/DSP", "Shure ANIUSB-MATRIX", UsbDeviceKind.Audio), bus: UsbBus.Usb2),
                    Port("C1/D4", 4, Device("C1/BT", "Poly BT700", UsbDeviceKind.Audio), bus: UsbBus.Usb2)), connectable: true)),
        ]),
    ];
}
