using UsbHelper.Core.Detection;
using UsbHelper.Detection.Windows;

namespace UsbHelper.Detection.Windows.Tests;

/// <summary>USB4 routers on Windows (#332), from the owner's Asus with a Parade PS9010 dock (#354).</summary>
public class Usb4RouterLinksTests
{
    private const string Host0 = @"PCI\VEN_8086&DEV_463E&SUBSYS_11112222&REV_02&USB4_MS_CM\3&11583659&0&6A";
    private const string Host1 = @"PCI\VEN_8086&DEV_466D&SUBSYS_11112222&REV_02&USB4_MS_CM\3&11583659&0&6B";
    private const string Root0 = @"USB4\ROOT_DEVICE_ROUTER&VID_8086&PID_463E\4&8469D8&0&0";
    private const string Dock = "USB4-router (1.0), Parade Technologies – PS9010";

    private static readonly IReadOnlyList<Usb4Node> Asus =
    [
        new(@"USB4\VIRTUAL_POWER_PDO\4&8469D8&0&0", Host0, ""),
        new(Root0, Host0, "USB4 rootrouter (1.0)"),
        new(@"USB4\ROOT_DEVICE_ROUTER&VID_8086&PID_466D\4&34C82E01&0&0", Host1, "USB4 rootrouter (1.0)"),
        new(@"USB4\VIRTUAL_POWER_PDO\4&34C82E01&0&0", Host1, ""),
        new(@"USB4\VID_1DA0&PID_9010\5&11B78259&0&1", Root0, Dock),
    ];

    [Fact]
    public void TheDockIsOneRouterAtDepthOneOnItsHostRouter()
    {
        var hosts = Usb4RouterLinks.Depths(Asus);

        Assert.Equal(1, hosts[Host0].Depth);
        Assert.Equal([Dock], hosts[Host0].Names);
        Assert.Equal(0, hosts[Host1].Depth); // The other port: a root router with nothing on it.
    }

    [Fact]
    public void ADockBehindADockIsDepthTwo()
    {
        IReadOnlyList<Usb4Node> chain = [.. Asus, new(@"USB4\VID_1DA0&PID_9010\6&22&0&1", @"USB4\VID_1DA0&PID_9010\5&11B78259&0&1", "Second dock")];

        Assert.Equal(2, Usb4RouterLinks.Depths(chain)[Host0].Depth);
    }

    // The host routers (PCI device 13, functions 2 and 3) share their PCI device with the Type-C xHCI (function 0),
    // which carries the dock's USB 3; the PCH controller is device 20.
    [Fact]
    public void AControllerIsLinkedToTheHostRoutersOnItsPciDevice()
    {
        var typeC = Usb4RouterLinks.Slot(["PCIROOT(0)#PCI(0D00)", "ACPI(_SB_)#ACPI(PC00)#ACPI(TXHC)"]);

        Assert.Equal("PCIROOT(0)#PCI(0D", typeC);
        Assert.Equal(typeC, Usb4RouterLinks.Slot(["PCIROOT(0)#PCI(0D02)", "ACPI(_SB_)#ACPI(PC00)#ACPI(TDM0)"]));
        Assert.NotEqual(typeC, Usb4RouterLinks.Slot(["PCIROOT(0)#PCI(1400)", "ACPI(_SB_)#ACPI(PC00)#ACPI(XHCI)"]));
        Assert.Null(Usb4RouterLinks.Slot(["ACPI(_SB_)#ACPI(PC00)"]));
        Assert.Null(Usb4RouterLinks.Slot([]));
    }

    [Fact]
    public void TheRoutersReachTheControllerNode()
    {
        var controller = new RawController(new RawDevNode(@"PCI\VEN_8086&DEV_461E\3&11583659&0&68", "Type-C controller", null), null, null)
        {
            Usb4Routers = 1,
            Usb4Link = $"USB4: {Dock}",
        };

        var node = Assert.Single(UsbTreeBuilder.Build([controller]));

        Assert.Equal(1, node.Usb4Routers);
        Assert.Equal($"USB4: {Dock}", node.Usb4Link);
    }

    // The link on the Asus: the Type-C xHCI (PCI device 13) gets the dock's router, the PCH xHCI (device 20), where the
    // dock's USB 2 half is, gets none: unknown, not 0.
    [Fact]
    public void TheTypeCControllerGetsTheDockAndThePchStaysUnknown()
    {
        var hosts = Usb4RouterLinks.Depths(Asus);
        IReadOnlyList<(string?, (int, IReadOnlyList<string>, Usb4LinkRate?))> slots =
        [
            (Usb4RouterLinks.Slot(["PCIROOT(0)#PCI(0D02)"]), hosts[Host0]),
            (Usb4RouterLinks.Slot(["PCIROOT(0)#PCI(0D03)"]), hosts[Host1]),
        ];

        Assert.Equal((1, $"USB4 link: {Dock}", (Usb4LinkRate?)null), Usb4RouterLinks.Link(slots, Usb4RouterLinks.Slot(["PCIROOT(0)#PCI(0D00)"])));
        Assert.Equal(((int?)null, (string?)null, (Usb4LinkRate?)null), Usb4RouterLinks.Link(slots, Usb4RouterLinks.Slot(["PCIROOT(0)#PCI(1400)"])));
        Assert.Equal(((int?)null, (string?)null, (Usb4LinkRate?)null), Usb4RouterLinks.Link(slots, null));
    }

    // Only USB4\VID_ nodes are routers: a USB4 node of an unseen kind does not deepen the count.
    [Fact]
    public void AnUnknownUsb4NodeIsNotARouter()
    {
        IReadOnlyList<Usb4Node> withOther = [.. Asus, new(@"USB4\SOMETHING_ELSE\1", @"USB4\VID_1DA0&PID_9010\5&11B78259&0&1", "Other")];

        Assert.Equal(1, Usb4RouterLinks.Depths(withOther)[Host0].Depth);
    }

    // #578: the raw values reported for USB4 device routers (#576), not yet confirmed on the owner's B540.
    [Theory]
    [InlineData(0x8u, 0x1u, "10 Gbps (1 × 10)")]
    [InlineData(0x8u, 0x2u, "20 Gbps (2 × 10)")]
    [InlineData(0x4u, 0x1u, "20 Gbps (1 × 20)")]
    [InlineData(0x4u, 0x2u, "40 Gbps (2 × 20)")]
    [InlineData(0x2u, 0x2u, "80 Gbps (2 × 40)")]
    [InlineData(0x2u, 0x4u, "120 / 40 Gbps (asymmetric)")]
    [InlineData(0x2u, 0x8u, "120 / 40 Gbps (asymmetric)")]
    public void TheRawValuesMapToTheRate(uint speed, uint width, string label) =>
        Assert.Equal(label, Usb4RouterLinks.Rate(speed, width)?.Label);

    [Theory]
    [InlineData(null, 0x2u)]
    [InlineData(0x4u, null)]
    [InlineData(0x1u, 0x2u)]
    [InlineData(0x4u, 0x3u)]
    [InlineData(0x2u, 0x1u)] // 40 Gbps lanes always run two.
    [InlineData(0x4u, 0x4u)] // Asymmetric only at 40 Gbps lanes.
    public void AnUnknownRawValueGivesNoRate(uint? speed, uint? width) =>
        Assert.Null(Usb4RouterLinks.Rate(speed, width));

    [Fact]
    public void TheDocksLinkRateReachesItsController()
    {
        IReadOnlyList<Usb4Node> nodes = [.. Asus.SkipLast(1), new(@"USB4\VID_1DA0&PID_9010\5&11B78259&0&1", Root0, Dock, 0x4, 0x2)];
        var hosts = Usb4RouterLinks.Depths(nodes);
        IReadOnlyList<(string?, (int, IReadOnlyList<string>, Usb4LinkRate?))> slots =
        [
            (Usb4RouterLinks.Slot(["PCIROOT(0)#PCI(0D02)"]), hosts[Host0]),
            (Usb4RouterLinks.Slot(["PCIROOT(0)#PCI(0D03)"]), hosts[Host1]),
        ];

        Assert.Equal("40 Gbps (2 × 20)", hosts[Host0].Rate?.Label);
        Assert.Null(hosts[Host1].Rate);
        Assert.Equal(Usb4LinkRate.Create(20, 2, false), Usb4RouterLinks.Link(slots, Usb4RouterLinks.Slot(["PCIROOT(0)#PCI(0D00)"])).Rate);
    }

    [Fact]
    public void TwoHostRoutersInUseGiveNoRate()
    {
        var rate = Usb4LinkRate.Create(20, 2, false);
        IReadOnlyList<(string?, (int, IReadOnlyList<string>, Usb4LinkRate?))> slots =
        [
            (Usb4RouterLinks.Slot(["PCIROOT(0)#PCI(0D02)"]), (1, ["A"], rate)),
            (Usb4RouterLinks.Slot(["PCIROOT(0)#PCI(0D03)"]), (1, ["B"], rate)),
        ];

        Assert.Null(Usb4RouterLinks.Link(slots, Usb4RouterLinks.Slot(["PCIROOT(0)#PCI(0D00)"])).Rate);
    }

    [Fact]
    public void TwoDocksOnOneHostRouterGiveNoRate()
    {
        IReadOnlyList<Usb4Node> nodes =
        [
            .. Asus.SkipLast(1),
            new(@"USB4\VID_1DA0&PID_9010\5&1&0&1", Root0, "A", 0x4, 0x2),
            new(@"USB4\VID_1DA0&PID_9010\5&2&0&3", Root0, "B", 0x8, 0x1),
        ];

        Assert.Null(Usb4RouterLinks.Depths(nodes)[Host0].Rate);
    }

    [Fact]
    public void ADockBehindADockKeepsTheFirstLinksRate()
    {
        IReadOnlyList<Usb4Node> nodes =
        [
            .. Asus.SkipLast(1),
            new(@"USB4\VID_1DA0&PID_9010\5&11B78259&0&1", Root0, Dock, 0x4, 0x2),
            new(@"USB4\VID_1DA0&PID_9010\6&22&0&1", @"USB4\VID_1DA0&PID_9010\5&11B78259&0&1", "Second dock", 0x8, 0x1),
        ];

        Assert.Equal(Usb4LinkRate.Create(20, 2, false), Usb4RouterLinks.Depths(nodes)[Host0].Rate);
    }

    [Theory]
    [InlineData(0x3u, new byte[] { 4, 0, 0, 0 }, 1u, 4u)]
    [InlineData(0x5u, new byte[] { 2, 0, 0, 0 }, 2u, 2u)]
    [InlineData(0x7u, new byte[] { 8, 0, 0, 0 }, 4u, 8u)]
    public void ANumberPropertyIsRead(uint type, byte[] buffer, uint size, uint value) =>
        Assert.Equal(value, Usb4RouterLinks.Number(type, buffer, size));

    [Fact]
    public void ANumberPropertyOfAnotherTypeIsNotRead()
    {
        Assert.Null(Usb4RouterLinks.Number(0x12, [65, 0], 2)); // A string.
        Assert.Null(Usb4RouterLinks.Number(0x7, [1, 0], 2)); // Too short.
    }
}
