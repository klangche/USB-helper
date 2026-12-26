using UsbHelper.Core.Detection;

namespace UsbHelper.Detection.Linux.Tests;

public class LinuxUsb4Tests
{
    // A controller 0000:00:0d.0 with a root hub, and a Thunderbolt host router on function 2 of the same PCI device.
    private static (FakeSysfs Sys, string Root, string Host) Laptop()
    {
        var sys = new FakeSysfs();
        var controller = sys.Controller("0000:00:0d.0");
        var root = sys.Device(controller, "usb1", ("maxchild", "1"), ("speed", "480"));
        Directory.CreateDirectory(Path.Combine(sys.Root, "bus", "thunderbolt", "devices"));
        var host = Router(sys, Path.Combine(sys.Root, "devices", "0000:00:0d.2", "domain0"), "0-0");
        return (sys, root, host);
    }

    private static string Router(FakeSysfs sys, string parent, string name, params (string File, string Value)[] files)
    {
        var path = Directory.CreateDirectory(Path.Combine(parent, name)).FullName;
        var type = files.Any(file => file.File == "rx_speed") || name.EndsWith("-0", StringComparison.Ordinal) ? "device" : "xdomain";
        File.WriteAllText(Path.Combine(path, "uevent"), $"DEVTYPE=thunderbolt_{type}\n");
        foreach (var (file, value) in files)
        {
            File.WriteAllText(Path.Combine(path, file), value + "\n");
        }
        FakeSysfs.Link(Path.Combine(sys.Root, "bus", "thunderbolt", "devices", name), path);
        return path;
    }

    private static (string, string)[] Dock(string name, string speed, string lanes) =>
        [("device_name", name), ("rx_speed", speed), ("tx_speed", speed), ("rx_lanes", lanes), ("tx_lanes", lanes)];

    [Fact]
    public void ADockAndOneBehindItAreCountedAndTheNearLinkIsRead()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var (sys, _, host) = Laptop();
        using var _ = sys;
        var dock = Router(sys, host, "0-1", Dock("Dock", "20.0 Gb/s", "2"));
        Router(sys, dock, "0-301", Dock("Screen", "10.0 Gb/s", "1"));

        var controller = Assert.Single(UsbTreeBuilder.Build(sys.Root));

        Assert.Equal((2, "USB4 link: Dock, Screen"), (controller.Usb4Routers, controller.Usb4Link));
        Assert.Equal(new Usb4LinkRate(20, 2, false), controller.Usb4Rate);
    }

    [Fact]
    public void AConnectedComputerIsNoRouter()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var (sys, _, host) = Laptop();
        using var _ = sys;
        Router(sys, host, "0-1", ("device_name", "other-pc"));

        var controller = Assert.Single(UsbTreeBuilder.Build(sys.Root));

        Assert.Equal((0, "USB4 link: no device routers"), (controller.Usb4Routers, controller.Usb4Link));
        Assert.Null(controller.Usb4Rate);
    }

    [Fact]
    public void AnOvercurrentIsShownOnlyWhenItHappensWhileWatching()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var (sys, root, _) = Laptop();
        using var _ = sys;
        var port = FakeSysfs.Port(root, 1, ("over_current_count", "2"));
        var detector = new LinuxUsbDetector(sys.Root);
        UsbNode Port() => detector.Enumerate()[0].Children[0].Children[0];

        Assert.Null(Port().FaultReason);
        File.WriteAllText(Path.Combine(port, "over_current_count"), "3\n");
        Assert.Equal(FaultReason.Overcurrent, Port().FaultReason);
        var device = sys.Device(root, "1-1", ("idVendor", "046d"), ("idProduct", "0001"));
        Assert.Null(Port().FaultReason);
        Assert.Null(Port().FaultReason);

        // The count rises one read before the device is gone: still shown.
        File.WriteAllText(Path.Combine(port, "over_current_count"), "4\n");
        Assert.Null(Port().FaultReason);
        File.Delete(Path.Combine(device, "idVendor"));
        Assert.Equal(FaultReason.Overcurrent, Port().FaultReason);
    }
}
