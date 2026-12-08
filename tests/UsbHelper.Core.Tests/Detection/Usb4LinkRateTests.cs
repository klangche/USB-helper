using UsbHelper.Core.Detection;

namespace UsbHelper.Core.Tests.Detection;

/// <summary>The USB4 link rate as a fact (#577): known lane speeds and widths only, unknown stays null.</summary>
public class Usb4LinkRateTests
{
    [Theory]
    [InlineData(10, 1, false, "10 Gbps (1 × 10)")]
    [InlineData(10, 2, false, "20 Gbps (2 × 10)")]
    [InlineData(20, 1, false, "20 Gbps (1 × 20)")]
    [InlineData(20, 2, false, "40 Gbps (2 × 20)")]
    [InlineData(40, 2, false, "80 Gbps (2 × 40)")]
    [InlineData(40, 2, true, "120 / 40 Gbps (asymmetric)")]
    public void AKnownRateIsLabelled(int laneGbps, int lanes, bool asymmetric, string label)
    {
        var rate = Usb4LinkRate.Create(laneGbps, lanes, asymmetric);

        Assert.NotNull(rate);
        Assert.Equal(label, rate.Label);
    }

    [Theory]
    [InlineData(null, 2, false)]
    [InlineData(20, null, false)]
    [InlineData(5, 2, false)]
    [InlineData(80, 2, false)]
    [InlineData(20, 3, false)]
    [InlineData(20, 0, false)]
    [InlineData(40, 1, false)] // Gen 4 always uses both lanes.
    [InlineData(20, 2, true)] // Asymmetric exists only at Gen 4.
    [InlineData(10, 2, true)]
    [InlineData(40, 1, true)]
    [InlineData(40, null, true)]
    public void AnUnknownValueIsNeverGuessed(int? laneGbps, int? lanes, bool asymmetric) =>
        Assert.Null(Usb4LinkRate.Create(laneGbps, lanes, asymmetric));

    [Fact]
    public void TheRateIsAFactAndComparesByValue()
    {
        var node = new UsbNode("c", UsbNodeKind.Controller, "Controller", []) { Usb4Rate = Usb4LinkRate.Create(20, 2, false) };

        Assert.Equal(node, node with { Usb4Rate = Usb4LinkRate.Create(20, 2, false) });
        Assert.False(UsbTreeDiff.SameTree(node, node with { Usb4Rate = Usb4LinkRate.Create(40, 2, false) }));
    }
}
