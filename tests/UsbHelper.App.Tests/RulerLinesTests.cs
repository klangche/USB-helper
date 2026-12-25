using UsbHelper.App.ViewModels;
using UsbHelper.Core.Detection;

namespace UsbHelper.App.Tests;

/// <summary>One limit line per kind, at the philosophy's lowest limit; tier 7 is USB's own max (owner 2026-12-25).</summary>
public class RulerLinesTests
{
    [Theory]
    [InlineData(5L, 7L, 5L, false)]
    [InlineData(null, 5L, 5L, true)]
    [InlineData(4L, 6L, 4L, false)]
    [InlineData(6L, 4L, 4L, true)]
    public void TheGeneralLineIsAtTheLowestLimit(long? recommended, long? max, long tier, bool isMax) =>
        Assert.Equal([new RulerLine(tier, isMax, null)], NodeViewModel.RulerLines(kind => kind == null ? (recommended, max) : (null, null)));

    [Fact]
    public void UsbsOwnMaxGetsNoLine() => Assert.Empty(NodeViewModel.RulerLines(_ => (null, 7)));

    [Fact]
    public void CameraAndAudioHaveOneLineEach() => Assert.Equal(
        [new RulerLine(5, false, null), new RulerLine(3, false, "C"), new RulerLine(4, true, "A")],
        NodeViewModel.RulerLines(kind => kind switch
        {
            UsbDeviceKind.Camera => (3, 4),
            UsbDeviceKind.Audio => (null, 4),
            _ => (5, 6),
        }));
}
