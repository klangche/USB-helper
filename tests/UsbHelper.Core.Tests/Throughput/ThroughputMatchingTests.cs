using UsbHelper.Core.Throughput;

namespace UsbHelper.Core.Tests.Throughput;

/// <summary>A disk or adapter is matched to its USB node through the device tree (#585).</summary>
public class ThroughputMatchingTests
{
    // A UASP drive behind a dock, as Windows chains it: disk, storage, interface, the drive, the dock's hub.
    private static readonly Dictionary<string, string> Parents = new(StringComparer.OrdinalIgnoreCase)
    {
        [@"SCSI\DISK&VEN_SAMSUNG\7&1"] = @"USB\VID_04E8&PID_61F5&MI_00\6&2",
        [@"USB\VID_04E8&PID_61F5&MI_00\6&2"] = @"USB\VID_04E8&PID_61F5\S123",
        [@"USB\VID_04E8&PID_61F5\S123"] = @"USB\VID_05E3&PID_0626\5&3",
        [@"USB\VID_05E3&PID_0626\5&3"] = @"PCI\VEN_8086&DEV_461E\3&4",
        [@"SCSI\DISK&VEN_NVME\4&9"] = @"PCI\VEN_144D&DEV_A80A\4&8",
        [@"USBSTOR\DISK&VEN_SANDISK&PROD_ULTRA\4C53&0"] = @"USB\VID_0781&PID_5581\4C53",
        [@"USB\VID_0781&PID_5581\4C53"] = @"USB\VID_05E3&PID_0626\5&3",
        ["loop-a"] = "loop-b",
        ["loop-b"] = "loop-a",
    };

    private static readonly HashSet<string> UsbNodes = new(
        [@"USB\VID_04E8&PID_61F5\S123", @"USB\VID_05E3&PID_0626\5&3", @"USB\VID_0781&PID_5581\4C53", @"USB\VID_0BDA&PID_8153\0001"],
        StringComparer.OrdinalIgnoreCase);

    private static string? ParentOf(string id) => Parents.GetValueOrDefault(id);

    [Fact]
    public void ADiskBelongsToTheNearestUsbNodeAboveIt() =>
        Assert.Equal(@"USB\VID_04E8&PID_61F5\S123", ThroughputMatching.OwnerOf(@"SCSI\DISK&VEN_SAMSUNG\7&1", ParentOf, UsbNodes));

    // A bulk-only stick: USBSTOR's disk sits right under the USB device.
    [Fact]
    public void ABulkOnlyDiskBelongsToItsStick() =>
        Assert.Equal(@"USB\VID_0781&PID_5581\4C53", ThroughputMatching.OwnerOf(@"USBSTOR\DISK&VEN_SANDISK&PROD_ULTRA\4C53&0", ParentOf, UsbNodes));

    // A USB network adapter's device node is the USB device itself.
    [Fact]
    public void AUsbNetworkAdapterIsItsOwnNode() =>
        Assert.Equal(@"USB\VID_0BDA&PID_8153\0001", ThroughputMatching.OwnerOf(@"USB\VID_0BDA&PID_8153\0001", ParentOf, UsbNodes));

    [Fact]
    public void ADiskInsideTheComputerBelongsToNone() =>
        Assert.Null(ThroughputMatching.OwnerOf(@"SCSI\DISK&VEN_NVME\4&9", ParentOf, UsbNodes));

    [Fact]
    public void ALoopInTheChainEnds() => Assert.Null(ThroughputMatching.OwnerOf("loop-a", ParentOf, UsbNodes));
}
