using UsbHelper.Core.Detection;

namespace UsbHelper.Core.Tests.Detection;

/// <summary>Names from the public usb.ids and pci.ids lists (#590).</summary>
public class HardwareIdsTests
{
    private const string Sample = """
        #
        # Version: 2026.11.25
        #

        # Syntax:
        # vendor  vendor_name
        #	device  device_name
        0bda  Realtek Semiconductor Corp.
        	5411  RTS5411 Hub
        		0001  an interface, not a product
        # a comment between products
        	8153  RTL8153 Gigabit Ethernet Adapter
        2109  VIA Labs, Inc.
        C 09  Hub
        	00  Unused
        """;

    [Fact]
    public void AKnownVendorAndProductAreNamed()
    {
        var ids = HardwareIds.Parse(new StringReader(Sample));

        Assert.Equal(("Realtek Semiconductor Corp.", "RTS5411 Hub"), ids.Find(0x0bda, 0x5411));
        Assert.Equal(("Realtek Semiconductor Corp.", "RTL8153 Gigabit Ethernet Adapter"), ids.Find(0x0bda, 0x8153));
    }

    [Fact]
    public void AnUnknownProductKeepsTheVendorAndAnUnknownVendorGivesNothing()
    {
        var ids = HardwareIds.Parse(new StringReader(Sample));

        Assert.Equal(("VIA Labs, Inc.", null), ids.Find(0x2109, 0x0817));
        Assert.Equal((null, null), ids.Find(0x1234, 0x5678));
    }

    [Fact]
    public void ClassSectionsAndInterfacesAreNotProducts()
    {
        var ids = HardwareIds.Parse(new StringReader(Sample));

        Assert.Equal(("VIA Labs, Inc.", null), ids.Find(0x2109, 0x0000)); // "\t00  Unused" belongs to class 09, not to VIA.
        Assert.Equal(("Realtek Semiconductor Corp.", null), ids.Find(0x0bda, 0x0001));
    }

    [Fact]
    public void TheEmbeddedListsAreRead()
    {
        Assert.Equal(("Linux Foundation", "2.0 root hub"), HardwareIds.Usb.Find(0x1d6b, 0x0002));
        Assert.Equal("Intel Corporation", HardwareIds.Pci.Find(0x8086, 0xffff).Vendor);
    }
}
