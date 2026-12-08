using UsbHelper.Detection.MacOS;

namespace UsbHelper.Detection.MacOS.Tests;

/// <summary>A disk or adapter matched to its USB node through recorded IOService chains (#586), by the Windows rule.</summary>
public class ServiceChainTests
{
    private const long Drive = 0x01120000;
    private const long Dock = 0x01100000;

    private static readonly HashSet<string> Tree = [UsbTreeBuilder.DeviceId(Drive), UsbTreeBuilder.DeviceId(Dock)];

    private static ChainLink Entry(string className) => new(className, false, null);

    private static ChainLink Usb(long location) => new("IOUSBHostDevice", true, location);

    // A bulk-only drive behind a dock.
    private static readonly ChainLink[] BulkOnly =
    [
        Entry("IOBlockStorageDriver"), Entry("IOBlockStorageServices"), Entry("IOSCSIPeripheralDeviceType00"),
        Entry("IOSCSILogicalUnitNub"), Entry("IOUSBMassStorageDriver"), Entry("IOUSBMassStorageInterfaceNub"),
        Entry("IOUSBHostInterface"), Usb(Drive), Usb(Dock), Entry("AppleT6000USBXHCI"),
    ];

    [Fact]
    public void ABulkOnlyDriveBelongsToItsDevice() => Assert.Equal(UsbTreeBuilder.DeviceId(Drive), ServiceChain.Owner(BulkOnly, Tree));

    [Fact]
    public void AUasDriveBelongsToItsDevice() =>
        Assert.Equal(UsbTreeBuilder.DeviceId(Drive), ServiceChain.Owner(
            [Entry("IOBlockStorageDriver"), Entry("IOBlockStorageServices"), Entry("IOSCSIPeripheralDeviceType00"),
             Entry("IOSCSILogicalUnitNub"), Entry("IOUSBAttachedSCSI"), Entry("IOUSBHostInterface"), Usb(Drive), Usb(Dock)], Tree));

    [Fact]
    public void AUsbNetworkAdapterBelongsToItsDevice() =>
        Assert.Equal(UsbTreeBuilder.DeviceId(Drive), ServiceChain.Owner(
            [Entry("IOEthernetInterface"), Entry("AppleUSBNCMData"), Entry("IOUSBHostInterface"), Usb(Drive), Usb(Dock)], Tree));

    [Fact]
    public void AThunderboltDiskBelongsToNone() =>
        Assert.Null(ServiceChain.Owner(
            [Entry("IOBlockStorageDriver"), Entry("IONVMeBlockStorageDevice"), Entry("IONVMeController"), Entry("IOPCIDevice")], Tree));

    // As on Windows: a USB device not in the tree is passed for the dock above it.
    [Fact]
    public void ADeviceNotInTheTreeIsPassedForTheDockAboveIt() =>
        Assert.Equal(UsbTreeBuilder.DeviceId(Dock), ServiceChain.Owner(BulkOnly, new HashSet<string> { UsbTreeBuilder.DeviceId(Dock) }));

    [Fact]
    public void AnEmptyChainBelongsToNone() => Assert.Null(ServiceChain.Owner([], Tree));

    // The id is the one the tree builder gives the same device.
    [Fact]
    public void TheIdIsTheTreesDeviceId()
    {
        var tree = UsbTreeBuilder.Build([new RegistryEntry("AppleT6000USBXHCI", "c", false, new Dictionary<string, object> { ["locationID"] = 0x01000000L },
            [new RegistryEntry("IOUSBHostDevice", "drive", true,
                new Dictionary<string, object> { ["locationID"] = Dock, ["idVendor"] = 0x0781L, ["idProduct"] = 0x5581L }, [])])]);

        Assert.Equal(tree[0].Children[0].Children[0].Children[0].Id, UsbTreeBuilder.DeviceId(Dock));
    }
}
