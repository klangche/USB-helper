using UsbHelper.Core.AvTest;

namespace UsbHelper.Detection.Linux.Tests;

public class LinuxCameraTests
{
    private static readonly uint Yuyv = Code("YUYV"), Mjpg = Code("MJPG");

    private static uint Code(string four) => (uint)(four[0] | (four[1] << 8) | (four[2] << 16) | (four[3] << 24));

    // A camera with YUYV 640x480 at 30 and MJPG 1920x1080 at 30, set to the first; delivers `frames` frames 1/30 s apart.
    private sealed class FakeCamera(int frames = 0) : IV4l2Device
    {
        private int sent;
        public uint Format = Yuyv, Width = 640, Height = 480;
        public readonly List<uint> Sets = [];
        public int Mapped;
        public uint Capabilities = V4l2.CaptureCapability | V4l2.StreamingCapability;
        public int RequestError;

        public int Ioctl(uint request, byte[] data)
        {
            const int invalid = 22;
            var index = V4l2.U32(data, 0);
            switch (request)
            {
                case V4l2.QueryCap:
                    "Room Cam"u8.CopyTo(data.AsSpan(16));
                    V4l2.Put(data, 84, V4l2.DeviceCapsGiven);
                    V4l2.Put(data, 88, Capabilities);
                    return 0;
                case V4l2.EnumFmt:
                    V4l2.Put(data, 44, index == 0 ? Yuyv : Mjpg);
                    return index < 2 ? 0 : invalid;
                case V4l2.EnumFrameSizes:
                    V4l2.Put(data, 8, 1);
                    V4l2.Put(data, 12, V4l2.U32(data, 4) == Yuyv ? 640u : 1920);
                    V4l2.Put(data, 16, V4l2.U32(data, 4) == Yuyv ? 480u : 1080);
                    return index == 0 ? 0 : invalid;
                case V4l2.EnumFrameIntervals:
                    V4l2.Put(data, 16, 1);
                    V4l2.Put(data, 20, 1);
                    V4l2.Put(data, 24, 30);
                    return index == 0 ? 0 : invalid;
                case V4l2.GetFormat:
                    V4l2.Put(data, 8, Width);
                    V4l2.Put(data, 12, Height);
                    V4l2.Put(data, 16, Format);
                    V4l2.Put(data, 24, Width * 2);
                    return 0;
                case V4l2.SetFormat:
                    (Width, Height, Format) = (V4l2.U32(data, 8), V4l2.U32(data, 12), V4l2.U32(data, 16));
                    Sets.Add(Width);
                    return 0;
                case V4l2.RequestBuffers:
                    return RequestError;
                case V4l2.QueryBuffer:
                    V4l2.Put(data, 72, 640 * 480 * 2);
                    return 0;
                case V4l2.Dequeue:
                    V4l2.Put(data, 0, (uint)(sent % 4));
                    V4l2.Put(data, 8, 640 * 480 * 2);
                    BitConverter.TryWriteBytes(data.AsSpan(24), 100L);
                    BitConverter.TryWriteBytes(data.AsSpan(32), sent++ * 1_000_000L / 30);
                    return 0;
                default:
                    return 0;
            }
        }

        public bool Wait(int milliseconds)
        {
            if (sent < frames)
            {
                return true;
            }
            Thread.Sleep(5);
            return false;
        }

        public nint Map(int length, uint offset) => ++Mapped;
        public void Copy(nint buffer, byte[] to, int length) { }
        public void Unmap(nint buffer, int length) => Mapped--;
        public void Dispose() { }
    }

    [Fact]
    public void ACameraIsListedWithItsSizesAndRates()
    {
        var camera = LinuxCameraReader.Describe(new FakeCamera(), "/dev/video0");

        Assert.Equal(("Room Cam", "/dev/video0"), (camera!.Name, camera.Id));
        Assert.Equal([new CameraMode(1920, 1080, 30) { IsNative = true }, new CameraMode(640, 480, 30)], camera.Modes);
    }

    [Theory]
    [InlineData("Integrated Camera: Integrated C", "Integrated Camera")]
    [InlineData("UVC Camera: HD", "UVC Camera: HD")]
    public void ADoubledDriverNameIsSaidOnce(string card, string name) => Assert.Equal(name, LinuxCameraReader.Name(card));

    [Fact]
    public void ANodeThatCapturesNoPictureIsNoCamera() =>
        Assert.Null(LinuxCameraReader.Describe(new FakeCamera { Capabilities = V4l2.StreamingCapability }, "/dev/video1"));

    [Fact]
    public void FramesAreCountedByTheDriversTimeAndTheFormatIsPutBack()
    {
        var camera = new FakeCamera(frames: 31);

        var measured = LinuxCameraMeter.Measure(camera, (1920, 1080), 0.2, null, (_, _) => null, default);

        Assert.Equal((31, "MJPG", 1920), (measured.Frames, measured.Format, measured.Width));
        Assert.Equal(30, measured.Fps, 2);
        Assert.Equal([1920u, 640u], camera.Sets);
        Assert.Equal(0, camera.Mapped);
    }

    [Fact]
    public void ACameraInUseSaysSoAndKeepsItsFormat()
    {
        var camera = new FakeCamera { RequestError = V4l2.Busy };

        var failure = Assert.Throws<InvalidOperationException>(() => LinuxCameraMeter.Measure(camera, (1920, 1080), 1, null, (_, _) => null, default));

        Assert.Equal("the camera is in use", failure.Message);
        Assert.Equal(640u, camera.Width);
    }

    [Fact]
    public void WhiteAndBlackComeOutOfAYuy2Frame()
    {
        var picture = LinuxCameraPicture.From("YUYV", [235, 128, 16, 128], 4, 2, 1, 4);

        Assert.Equal([255, 255, 255, 255, 0, 0, 0, 255], picture!.Bgra);
    }

    [Fact]
    public void AShortFrameGivesNoPicture() => Assert.Null(LinuxCameraPicture.From("NV12", new byte[4], 4, 2, 2, 2));
}
