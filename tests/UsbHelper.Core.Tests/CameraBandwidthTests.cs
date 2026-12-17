using UsbHelper.Core.AvTest;
using UsbHelper.Core.Detection;

namespace UsbHelper.Core.Tests;

public class CameraBandwidthTests
{
    // #922: raw 1080p at 30 fps needs about 995 Mbit/s, far more than USB 2 can carry.
    [Fact]
    public void Raw_1080p30_does_not_fit_usb2_but_fits_usb3()
    {
        var onUsb2 = CameraBandwidth.Of("YUY2", 1920, 1080, 30, UsbLinkSpeed.High);
        Assert.Equal(995.3, onUsb2.RequiredMbps!.Value, 1);
        Assert.True(onUsb2.TooBig);
        Assert.False(CameraBandwidth.Of("YUY2", 1920, 1080, 30, UsbLinkSpeed.Super).TooBig);
    }

    [Fact]
    public void A_compressed_format_has_no_computed_rate()
    {
        var info = CameraBandwidth.Of("dmb1", 1920, 1080, 30, UsbLinkSpeed.High);
        Assert.True(info.Compressed);
        Assert.Equal("MJPEG", info.Format);
        Assert.Null(info.RequiredMbps);
        Assert.Null(info.TooBig);
    }

    [Fact]
    public void Four_character_codes_read_as_text()
    {
        Assert.Equal("2vuy", CameraBandwidth.FourCc(0x32767579));
        Assert.Equal("YUY2", CameraBandwidth.Normalize(CameraBandwidth.FourCc(0x79757673)));
    }

    [Fact]
    public void An_unknown_link_is_not_judged() => Assert.Null(CameraBandwidth.Of("NV12", 1280, 720, 30, null).TooBig);
}
