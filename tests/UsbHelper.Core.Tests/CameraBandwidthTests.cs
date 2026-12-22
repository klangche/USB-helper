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
    public void A_format_the_system_may_have_decoded_is_never_called_too_big() =>
        Assert.Null(CameraBandwidth.Of("420v", 1920, 1080, 30, UsbLinkSpeed.High).TooBig);

    [Fact]
    public void An_unknown_link_is_not_judged() => Assert.Null(CameraBandwidth.Of("NV12", 1280, 720, 30, null).TooBig);

    // #922: the computer's own load, measured the same way on every system.
    [Fact]
    public void Cpu_load_is_the_busy_share_between_two_readings()
    {
        Assert.Equal(90, CpuLoad.Percent(new CpuTimes(100, 1000), new CpuTimes(1000, 2000)));
        Assert.True(CpuLoad.IsBusy(90));
        Assert.False(CpuLoad.IsBusy(40));
        Assert.Null(CpuLoad.Percent(null, new CpuTimes(1, 2)));
        Assert.Null(CpuLoad.Percent(new CpuTimes(5, 5), new CpuTimes(5, 5)));
    }
}
