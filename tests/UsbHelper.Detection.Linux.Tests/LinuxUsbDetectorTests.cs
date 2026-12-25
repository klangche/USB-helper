using UsbHelper.Core.Detection;

namespace UsbHelper.Detection.Linux.Tests;

// The fake trees are symbolic links, which Windows only lets an elevated user create; the detector runs on Linux only.
public class LinuxUsbDetectorTests
{
    private static (string, string)[] Hub(string speed, int ports, params (string, string)[] more) =>
        [("bDeviceClass", "09"), ("speed", speed), ("maxchild", ports.ToString()), .. more];

    private static IReadOnlyList<UsbNode> Read(FakeSysfs sys) => new LinuxUsbDetector(sys.Root).Enumerate();

    private static IReadOnlyList<UsbNode> Ports(IReadOnlyList<UsbNode> tree) => tree.Single().Children.Single().Children;

    [Fact]
    public void BothBusesOfAControllerShareOneRootHub()
    {
        if (OperatingSystem.IsWindows()) return;
        using var sys = new FakeSysfs();
        var controller = sys.Controller("0000:00:14.0", ("vendor", "0x8086"), ("device", "0xa0ed"));
        sys.Device(controller, "usb1", Hub("480", 2));
        sys.Device(controller, "usb2", Hub("10000", 1));

        var tree = Read(sys);

        Assert.Equal("usb-controller-0000:00:14.0", tree.Single().Id);
        Assert.Contains("Intel", tree.Single().Name); // named from the public PCI list
        Assert.Equal([(1, UsbBus.Usb2), (2, UsbBus.Usb2), (3, UsbBus.Usb3)], Ports(tree).Select(p => (p.PortNumber!.Value, p.Bus!.Value)));
        Assert.Equal(3, Ports(tree).Select(p => p.Id).Distinct().Count());
    }

    [Fact]
    public void ADeviceBehindAHubHasItsNameSpeedAndKind()
    {
        if (OperatingSystem.IsWindows()) return;
        using var sys = new FakeSysfs();
        var root = sys.Device(sys.Controller("0000:00:14.0"), "usb1", Hub("480", 1));
        var hub = sys.Device(root, "1-1", Hub("480", 2, ("idVendor", "05e3"), ("idProduct", "0610"), ("product", "USB2.0 Hub")));
        var camera = sys.Device(hub, "1-1.2", ("bDeviceClass", "ef"), ("speed", "480"), ("product", "Room Cam"), ("idVendor", "046d"), ("idProduct", "0001"));
        FakeSysfs.Interface(camera, 0, "0e");
        FakeSysfs.Interface(camera, 1, "01");

        var onRoot = Ports(Read(sys)).Single().Children.Single();

        Assert.Equal((UsbNodeKind.Hub, "USB2.0 Hub", (ushort?)0x05e3), (onRoot.Kind, onRoot.Name, onRoot.VendorId));
        Assert.Equal(2, onRoot.Children.Count);
        Assert.Empty(onRoot.Children[0].Children);
        var device = onRoot.Children[1].Children.Single();
        Assert.Equal((UsbNodeKind.Device, "Room Cam", UsbDeviceKind.CameraAndAudio, UsbLinkSpeed.High),
            (device.Kind, device.Name, device.DeviceKind!.Value, device.LinkSpeed!.Value));
    }

    [Fact]
    public void AnAudioDevicesDirectionComesFromItsDescriptors()
    {
        if (OperatingSystem.IsWindows()) return;
        using var sys = new FakeSysfs();
        var root = sys.Device(sys.Controller("0000:00:14.0"), "usb1", Hub("480", 1));
        var microphone = sys.Device(root, "1-1", ("bDeviceClass", "00"), ("speed", "12"), ("product", "Mic"), ("idVendor", "1234"));
        FakeSysfs.Interface(microphone, 0, "01");
        // The device descriptor, then a configuration with one AudioStreaming interface and an isochronous IN endpoint.
        byte[] device = [18, 1, .. new byte[16]];
        byte[] configuration = [9, 2, 25, 0, 1, 1, 0, 0x80, 50, 9, 4, 1, 1, 1, 1, 2, 0, 0, 7, 5, 0x81, 0x05, 0, 1, 1];
        File.WriteAllBytes(Path.Combine(microphone, "descriptors"), [.. device, .. configuration]);

        Assert.Equal(AudioDirections.Input, Ports(Read(sys)).Single().Children.Single().Audio);
    }

    [Theory]
    [InlineData("hotplug", true)]
    [InlineData("hardwired", false)]
    [InlineData("not used", false)]
    [InlineData("unknown", null)]
    public void TheConnectTypeSaysWhetherAPortIsForTheUser(string connectType, bool? expected)
    {
        if (OperatingSystem.IsWindows()) return;
        using var sys = new FakeSysfs();
        var root = sys.Device(sys.Controller("0000:00:14.0"), "usb1", Hub("480", 1));
        FakeSysfs.Port(root, 1, ("connect_type", connectType));

        Assert.Equal(expected, Ports(Read(sys)).Single().UserConnectable);
    }

    [Fact]
    public void PeerLinksJoinTheUsb2AndUsb3HalvesOfAConnector()
    {
        if (OperatingSystem.IsWindows()) return;
        using var sys = new FakeSysfs();
        var controller = sys.Controller("0000:00:14.0");
        var two = FakeSysfs.Port(sys.Device(controller, "usb1", Hub("480", 1)), 1);
        var three = FakeSysfs.Port(sys.Device(controller, "usb2", Hub("5000", 1)), 1);
        FakeSysfs.Link(Path.Combine(two, "peer"), three);
        FakeSysfs.Link(Path.Combine(three, "peer"), two);
        Directory.CreateDirectory(Path.Combine(two, "connector")); // the kernel's USB-C connector link

        var ports = Ports(Read(sys));

        Assert.Equal(ports[1].Id, ports[0].CompanionPortId);
        Assert.Equal(ports[0].Id, ports[1].CompanionPortId);
        Assert.Equal([true, null], ports.Select(p => p.UsbC));
    }

    // The kernel makes a device's folder before its interface folders, so a read can land in between.
    [Fact]
    public async Task TheWatchReportsAKindThatArrivesLater()
    {
        if (OperatingSystem.IsWindows()) return;
        using var sys = new FakeSysfs();
        var root = sys.Device(sys.Controller("0000:00:14.0"), "usb1", Hub("480", 1));
        var camera = sys.Device(root, "1-1", ("speed", "480"), ("product", "Cam"), ("idVendor", "046d"));
        var detector = new LinuxUsbDetector(sys.Root);
        var seen = new TaskCompletionSource<IReadOnlyList<UsbChange>>();

        using var watch = detector.Watch(detector.Enumerate(), seen.SetResult);
        FakeSysfs.Interface(camera, 0, "0e");
        var changes = await seen.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(UsbDeviceKind.Camera, changes.Single().Node.Children.Single().DeviceKind);
    }

    [Fact]
    public void ADeviceGoneDuringTheReadLeavesItsPortEmpty()
    {
        if (OperatingSystem.IsWindows()) return;
        using var sys = new FakeSysfs();
        var root = sys.Device(sys.Controller("0000:00:14.0"), "usb1", Hub("480", 1));
        sys.Device(root, "1-1"); // unplugged: the folder is still there, its files are gone

        Assert.Empty(Ports(Read(sys)).Single().Children);
    }

    [Fact]
    public async Task TheWatchReportsAPluggedInDevice()
    {
        if (OperatingSystem.IsWindows()) return;
        using var sys = new FakeSysfs();
        var root = sys.Device(sys.Controller("0000:00:14.0"), "usb1", Hub("480", 1));
        var detector = new LinuxUsbDetector(sys.Root);
        var seen = new TaskCompletionSource<IReadOnlyList<UsbChange>>();

        using var watch = detector.Watch(detector.Enumerate(), seen.SetResult);
        sys.Device(root, "1-1", ("speed", "12"), ("product", "Mouse"), ("idVendor", "046d"));
        var changes = await seen.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal((UsbChangeKind.Added, "Mouse"), (changes.Single().Kind, changes.Single().Node.Children.Single().Name));
    }
}
