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

        Assert.Equal("Genesys Hub", named.Name);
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

        Assert.Equal("Microchip USB 2.0 Hub", named.Name);
        Assert.Equal("Microchip Technology USB 2.0 Hub", named.ListName);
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
}
