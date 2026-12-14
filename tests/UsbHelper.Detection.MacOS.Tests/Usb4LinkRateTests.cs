using UsbHelper.Core.Detection;
using UsbHelper.Detection.MacOS;

namespace UsbHelper.Detection.MacOS.Tests;

/// <summary>
/// #579: the USB4 link rate from the IORegistry's IOThunderboltPort entries. The values are from the owner's
/// MacBook Pro M1 with a PS9010 dock on receptacle 3 (diagnostics.json, macOS 27.2.1, #765).
/// </summary>
public class Usb4LinkRateTests
{
    private static ThunderboltBus Bus(bool connected = true, int depth = 1, string receptacle = "3", params string[] devices) =>
        new("thunderboltusb4_bus_2", receptacle, connected ? "receptacle_connected" : "receptacle_no_devices_connected", "40 Gb/s",
            connected, devices.Length > 0 ? devices : connected ? ["PS9010"] : [], depth);

    // The Mac's own ports as recorded: receptacle 3 is the dock's link; receptacles 1 and 2 are idle but still read a speed and width.
    private static readonly ThunderboltPortLink[] Recorded =
    [
        new("1", 4, 1, 200), new("2", 4, 1, 200), new("3", 4, 2, 400),
        new("3", 4, 2, 0), // the second port of the same receptacle, no bandwidth of its own
    ];

    [Fact]
    public void TheDockOnReceptacleThreeIsFortyGigabitTwoByTwenty()
    {
        var rate = MacThunderbolt.LinkRate(Bus(), Recorded);

        Assert.Equal(new Usb4LinkRate(20, 2, false), rate);
        Assert.Equal("40 Gbps (2 × 20)", rate!.Label);
    }

    [Fact]
    public void ASlowerLinkReadsLower() =>
        Assert.Equal("10 Gbps (1 × 10)", MacThunderbolt.LinkRate(Bus(), [new("3", 8, 1, 100)])!.Label);

    [Fact]
    public void AnIdleReceptacleHasNoLinkEvenThoughItsPortReadsASpeed() =>
        Assert.Null(MacThunderbolt.LinkRate(Bus(connected: false, depth: 0, receptacle: "1"), Recorded));

    [Fact]
    public void ARouterBehindARouterIsNotTheFirstLink() =>
        Assert.Null(MacThunderbolt.LinkRate(Bus(depth: 2, devices: ["PS9010", "Display"]), Recorded));

    [Fact]
    public void ReadingsThatDisagreeOrAreUnknownGiveNothing()
    {
        Assert.Null(MacThunderbolt.LinkRate(Bus(), [new("3", 4, 2, 200)])); // bandwidth is not speed x width
        Assert.Null(MacThunderbolt.LinkRate(Bus(), [new("3", 3, 2, 400)])); // not a lane speed USB4 defines
        Assert.Null(MacThunderbolt.LinkRate(Bus(), [new("3", 4, 3, 600)])); // width 3 is not read as a rate
        Assert.Null(MacThunderbolt.LinkRate(Bus(), [new("2", 4, 2, 400)])); // another receptacle
        Assert.Null(MacThunderbolt.LinkRate(Bus(), null)); // the ports could not be read
    }

    [Fact]
    public void TheRateIsOnTheControllerOfThatBus()
    {
        var controller = new RegistryEntry("AppleT6000USBXHCI", "AppleT6000USBXHCI@02000000", false,
            new Dictionary<string, object> { ["locationID"] = 0x02000000L }, []);

        var node = UsbTreeBuilder.Build([controller], [Bus()], Recorded).Single();

        Assert.Equal(new Usb4LinkRate(20, 2, false), node.Usb4Rate);
        Assert.Null(UsbTreeBuilder.Build([controller], [Bus()]).Single().Usb4Rate); // no ports read, no rate
    }
}
