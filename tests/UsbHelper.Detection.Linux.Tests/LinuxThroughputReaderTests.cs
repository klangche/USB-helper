using UsbHelper.Core.Throughput;

namespace UsbHelper.Detection.Linux.Tests;

public class LinuxThroughputReaderTests
{
    private static string Folder(string path, params (string File, string Value)[] files)
    {
        Directory.CreateDirectory(path);
        foreach (var (file, value) in files)
        {
            File.WriteAllText(Path.Combine(path, file), value + "\n");
        }
        return path;
    }

    [Fact]
    public void DisksAndAdaptersUnderAUsbDeviceAreOnItsNode()
    {
        if (OperatingSystem.IsWindows()) return; // links need an elevated user there
        using var sys = new FakeSysfs();
        var root = sys.Device(sys.Controller("0000:00:14.0"), "usb1", ("bDeviceClass", "09"), ("speed", "480"), ("maxchild", "2"));
        var stick = sys.Device(root, "1-1", ("idVendor", "0781"), ("speed", "480"));
        var lan = sys.Device(root, "1-2", ("idVendor", "0bda"), ("speed", "480"));
        var disk = Folder(Path.Combine(stick, "1-1:1.0", "host0", "block", "sda"), ("stat", "  5 0 100 9 7 0 200 9 0 0 0"));
        var inside = Folder(Path.Combine(sys.Root, "devices", "ata1", "block", "sdb"), ("stat", "1 0 1 0 1 0 1 0 0 0 0"));
        var adapter = Folder(Path.Combine(lan, "1-2:1.0", "net", "enx1"));
        Folder(Path.Combine(adapter, "statistics"), ("rx_bytes", "10"), ("tx_bytes", "20"), ("rx_packets", "1"), ("tx_packets", "2"));
        Directory.CreateDirectory(Path.Combine(sys.Root, "block"));
        Directory.CreateDirectory(Path.Combine(sys.Root, "class", "net"));
        FakeSysfs.Link(Path.Combine(sys.Root, "block", "sda"), disk);
        FakeSysfs.Link(Path.Combine(sys.Root, "block", "sdb"), inside);
        FakeSysfs.Link(Path.Combine(sys.Root, "class", "net", "enx1"), adapter);
        var ids = new HashSet<string> { "usb-device-0000:00:14.0-usb2-1", "usb-device-0000:00:14.0-usb2-2" };

        var sources = new LinuxThroughputReader(sys.Root).Read(ids);

        Assert.Equal(
            [new ThroughputSource("disk-sda@usb-device-0000:00:14.0-usb2-1", "usb-device-0000:00:14.0-usb2-1", new ThroughputCounters(51200, 102400, 12)),
             new ThroughputSource("enx1@usb-device-0000:00:14.0-usb2-2", "usb-device-0000:00:14.0-usb2-2", new ThroughputCounters(10, 20, 3))],
            sources);
    }
}
