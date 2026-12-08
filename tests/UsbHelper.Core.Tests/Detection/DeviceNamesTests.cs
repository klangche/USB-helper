using UsbHelper.Core.Detection;

namespace UsbHelper.Core.Tests.Detection;

/// <summary>A hub or device without a product name of its own is named from the public USB ID list (#591).</summary>
public class DeviceNamesTests
{
    [Fact]
    public void AListedDeviceIsNamedByVendorAndProductAndKeepsTheSystemName()
    {
        var hub = new UsbNode("hub", UsbNodeKind.Hub, "Generic USB Hub", []) { VendorId = 0x05E3, ProductId = 0x0610 };

        var named = DeviceNames.FromList(hub);

        Assert.Equal("HUB Genesys", named.Name);
        Assert.Equal("Genesys Logic Hub", named.ListName);
        Assert.Equal("Generic USB Hub", named.SystemName);
    }

    [Fact]
    public void UnknownOrUnlistedIdsLeaveTheNodeAsItIs()
    {
        var noIds = new UsbNode("a", UsbNodeKind.Device, "Unknown USB device", []);
        var unlisted = noIds with { VendorId = 0x05E3, ProductId = 0xFFFE };

        Assert.Same(noIds, DeviceNames.FromList(noIds));
        Assert.Same(unlisted, DeviceNames.FromList(unlisted));
    }

    // #648: the tree shows the vendor's first word; the full name is kept for the hover.
    [Fact]
    public void TheTreeNameIsShortAndTheFullNameIsKept()
    {
        var hub = new UsbNode("hub", UsbNodeKind.Hub, "Generic USB Hub", []) { VendorId = 0x0424, ProductId = 0x2514 };

        var named = DeviceNames.FromList(hub);

        Assert.Equal("HUB Microchip USB 2.0", named.Name);
        Assert.Equal("Microchip Technology USB 2.0 Hub", named.ListName);
    }

    [Theory]
    [InlineData("USB2.0 Hub", "HUB Microchip USB 2.0")]
    [InlineData("4-Port USB 3.0 Hub", "HUB Microchip USB 3.0")]
    [InlineData("USB 3 Hub", "HUB Microchip USB 3")]
    [InlineData("Hub", "HUB Microchip")]
    [InlineData("USB4 Hub", "HUB Microchip USB 4")]
    [InlineData("USB4715 high-speed hub", "HUB Microchip")]
    [InlineData("SMSC USB20H04 3-Port Hub", "HUB Microchip")]
    public void AHubIsNamedHubMakerAndUsbVersion(string product, string expected)
    {
        Assert.Equal(expected, DeviceNames.HubName("Microchip", product));
    }

    [Fact]
    public void AProductThatAlreadyNamesItsVendorIsNamedAlone()
    {
        var scanner = new UsbNode("s", UsbNodeKind.Device, "Unknown USB device", []) { VendorId = 0x03F0, ProductId = 0x0805 };

        Assert.Equal("HP4470C", DeviceNames.FromList(scanner).Name);
    }

    [Fact]
    public void NamingTwiceKeepsTheFirstSystemName()
    {
        var hub = new UsbNode("hub", UsbNodeKind.Hub, "USB hub", []) { VendorId = 0x05E3, ProductId = 0x0610 };

        Assert.Equal("USB hub", DeviceNames.FromList(DeviceNames.FromList(hub)).SystemName);
    }

    [Theory]
    [InlineData("Genesys Logic, Inc.", "Genesys Logic")]
    [InlineData("Realtek Semiconductor Corp.", "Realtek Semiconductor")]
    [InlineData("Logitech, Inc.", "Logitech")]
    [InlineData("Terminus Technology Inc.", "Terminus Technology")]
    [InlineData("Intel Corp.", "Intel")]
    [InlineData("Inc.", "Inc.")]
    [InlineData("Nuand LLC", "Nuand")]
    [InlineData("Altium Limited", "Altium")]
    [InlineData("Gampaq Co.Ltd", "Gampaq")]
    [InlineData("Midiplus Co, Ltd.", "Midiplus")]
    [InlineData("HP, Inc", "HP")]
    [InlineData("Wiener, Plein & Baus", "Wiener, Plein & Baus")]
    [InlineData("Microchip Technology, Inc. (formerly SMSC)", "Microchip Technology")]
    [InlineData("Padix Co., Ltd (Rockfire)", "Padix")]
    [InlineData("Elmeg GmbH & Co., Ltd", "Elmeg")]
    [InlineData("Carry Computer Eng., Co., Ltd", "Carry Computer Eng.")]
    [InlineData("[Maxxter]", "[Maxxter]")]
    public void CompanyEndingsAreDropped(string vendor, string expected) =>
        Assert.Equal(expected, DeviceNames.ShortVendor(vendor));

    // #645: controllers from the PCI ID list, the same on Windows and macOS.
    [Theory]
    [InlineData(0x8086, 0x7ae0, "Intel 600 Series Chipset Family USB 3.2 Gen 2x2 (20Gbs)", "Intel 600 Series Chipset Family USB 3.2 Gen 2x2 (20Gbs) XHCI Host Controller")]
    [InlineData(0x8086, 0x9a13, "Intel 11th Gen Core Processor USB-C", "Intel 11th Gen Core Processor USB-C xHCI")]
    [InlineData(0x1022, 0x15b6, "AMD Raphael/Granite Ridge USB 3.1", "Advanced Micro Devices Raphael/Granite Ridge USB 3.1 xHCI")]
    [InlineData(0x1b21, 0x3242, "ASMedia ASM3242 USB 3.2", "ASMedia Technology ASM3242 USB 3.2 Host Controller")]
    public void AControllerIsNamedFromThePciList(int vendor, int device, string name, string listName)
    {
        var controller = new UsbNode("c", UsbNodeKind.Controller, "USB xHCI Compliant Host Controller", []);

        var named = DeviceNames.FromPciList(controller, vendor, device);

        Assert.Equal(name, named.Name);
        Assert.Equal(listName, named.ListName);
        Assert.Equal("USB xHCI Compliant Host Controller", named.SystemName);
    }

    // EHCI stays: it tells a chip's USB 2 companion from its xHCI on the same computer.
    [Fact]
    public void CompanionControllersKeepDifferentNames()
    {
        var controller = new UsbNode("c", UsbNodeKind.Controller, "Controller", []);

        Assert.Equal("Intel Wildcat Point-LP USB EHCI", DeviceNames.FromPciList(controller, 0x8086, 0x9ca6).Name);
        Assert.Equal("Intel Wildcat Point-LP USB", DeviceNames.FromPciList(controller, 0x8086, 0x9cb1).Name);
    }

    [Fact]
    public void AControllerWithoutListedPciIdsKeepsItsName()
    {
        var controller = new UsbNode("c", UsbNodeKind.Controller, "AppleT6000USBXHCI@01000000", []);

        Assert.Same(controller, DeviceNames.FromPciList(controller, null, null)); // Apple silicon: not a PCI device.
        Assert.Same(controller, DeviceNames.FromPciList(controller, 0x8086, null));
        Assert.Same(controller, DeviceNames.FromPciList(controller, 0x1234, 0x5678));
    }
}
