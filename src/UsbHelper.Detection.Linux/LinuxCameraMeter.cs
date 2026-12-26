using System.Diagnostics;
using UsbHelper.Core.AvTest;

namespace UsbHelper.Detection.Linux;

/// <summary>
/// Streams from a camera through Video4Linux2 and counts its frames. The format is the one on the wire (the kernel
/// decodes nothing). Nothing is saved. A format set for the test is put back afterwards.
/// </summary>
public static class LinuxCameraMeter
{
    private const uint Capture = 1, MemoryMapped = 1, DamagedFrame = 0x40;

    private static int Drawable(string format) => format switch { "YUYV" or "UYVY" => 3, "NV12" => 2, "MJPG" or "JPEG" => 1, _ => 0 };

    // The app may quit while a camera runs: the run is stopped and waited for, so the camera gets its format back.
    private static readonly CancellationTokenSource Quitting = new();
    private static readonly List<Task> Running = [];

    static LinuxCameraMeter() => AppDomain.CurrentDomain.ProcessExit += (_, _) =>
    {
        Quitting.Cancel();
        Task[] open;
        lock (Running)
        {
            open = [.. Running];
        }
        try
        {
            _ = Task.WaitAll(open, TimeSpan.FromSeconds(2));
        }
        catch (AggregateException)
        {
            // Cancelled, as asked.
        }
    };

    public static Task<CameraMeasurement> MeasureAsync(
        string path, (int Width, int Height)? size, double seconds, Action<CameraPreview>? preview,
        Func<byte[], int, CameraPreview?> decodeJpeg, CancellationToken cancel)
    {
        var run = Task.Run(
            () =>
            {
                using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancel, Quitting.Token);
                using var device = V4l2.Open(path, out var error) ?? throw Failure(error);
                return Measure(device, size, seconds, preview, decodeJpeg, stop.Token);
            },
            cancel);
        lock (Running)
        {
            Running.RemoveAll(task => task.IsCompleted);
            Running.Add(run);
        }
        return run;
    }

    internal static CameraMeasurement Measure(
        IV4l2Device device, (int Width, int Height)? size, double seconds, Action<CameraPreview>? preview,
        Func<byte[], int, CameraPreview?> decodeJpeg, CancellationToken cancel)
    {
        var before = V4l2.Data(208, (0, Capture));
        Check(device.Ioctl(V4l2.GetFormat, before));
        var rateBefore = V4l2.Data(204, (0, Capture));
        var hasRate = device.Ioctl(V4l2.GetParm, rateBefore) == 0;
        var format = (byte[])before.Clone();
        var changed = false;
        try
        {
            // The fastest offer at the wanted size; at the same rate one a preview can be drawn from, uncompressed first.
            if (size is { } wanted && LinuxCameraReader.Offers(device)
                    .Where(offer => (offer.Width, offer.Height) == (wanted.Width, wanted.Height))
                    .OrderByDescending(offer => offer.Fps).ThenByDescending(offer => Drawable(V4l2.FourCc(offer.Format)))
                    .FirstOrDefault() is { } best)
            {
                V4l2.Put(format, 8, (uint)best.Width);
                V4l2.Put(format, 12, (uint)best.Height);
                V4l2.Put(format, 16, best.Format);
                V4l2.Put(format, 24, 0);
                V4l2.Put(format, 28, 0);
                Check(device.Ioctl(V4l2.SetFormat, format));
                changed = true;
                if (best.Numerator > 0)
                {
                    _ = device.Ioctl(V4l2.SetParm, V4l2.Data(204, (0, Capture), (12, best.Numerator), (16, best.Denominator)));
                }
            }
            return Stream(device, format, seconds, preview, decodeJpeg, cancel);
        }
        finally
        {
            if (changed)
            {
                _ = device.Ioctl(V4l2.SetFormat, before);
                if (hasRate)
                {
                    _ = device.Ioctl(V4l2.SetParm, rateBefore);
                }
            }
        }
    }

    private static CameraMeasurement Stream(
        IV4l2Device device, byte[] format, double seconds, Action<CameraPreview>? preview,
        Func<byte[], int, CameraPreview?> decodeJpeg, CancellationToken cancel)
    {
        var width = (int)V4l2.U32(format, 8);
        var height = (int)V4l2.U32(format, 12);
        var wire = V4l2.FourCc(V4l2.U32(format, 16));
        var rowBytes = (int)V4l2.U32(format, 24);
        var request = V4l2.Data(20, (0, 4), (4, Capture), (8, MemoryMapped));
        Check(device.Ioctl(V4l2.RequestBuffers, request));
        var buffers = new List<(nint At, int Length)>();
        var type = V4l2.Data(4, (0, Capture));
        var times = new List<double>();
        Task drawing = Task.CompletedTask;
        try
        {
            for (uint index = 0; index < V4l2.U32(request, 0); index++)
            {
                var buffer = Buffer(index);
                Check(device.Ioctl(V4l2.QueryBuffer, buffer));
                var length = (int)V4l2.U32(buffer, 72);
                var at = device.Map(length, V4l2.U32(buffer, 64));
                if (at == 0)
                {
                    throw new InvalidOperationException("the camera could not be read");
                }
                buffers.Add((at, length));
                Check(device.Ioctl(V4l2.Queue, buffer));
            }
            Check(device.Ioctl(V4l2.StreamOn, type));
            var clock = Stopwatch.StartNew();
            var lastPreview = TimeSpan.Zero;
            var latestAt = TimeSpan.Zero;
            CameraLive? latest = null;
            // Stopped early: what was measured up to then is still returned.
            while (clock.Elapsed.TotalSeconds < seconds && !cancel.IsCancellationRequested)
            {
                if (!device.Wait(100))
                {
                    continue;
                }
                var buffer = Buffer(0);
                var error = device.Ioctl(V4l2.Dequeue, buffer);
                if (error == V4l2.NoDevice)
                {
                    break;
                }
                if (error != 0)
                {
                    Thread.Sleep(1);
                    continue;
                }
                var index = (int)V4l2.U32(buffer, 0);
                var used = (int)Math.Min(V4l2.U32(buffer, 8), buffers[index].Length);
                // A frame the driver marks as damaged did not arrive whole: it is not counted.
                if (used > 0 && (V4l2.U32(buffer, 12) & DamagedFrame) == 0)
                {
                    // The driver's capture time: seconds and microseconds, 64 bits each.
                    var stamp = BitConverter.ToInt64(buffer, 24) + (BitConverter.ToInt64(buffer, 32) / 1e6);
                    var at = stamp > 0 ? stamp : clock.Elapsed.TotalSeconds;
                    if (times.Count == 0 || at > times[^1])
                    {
                        times.Add(at);
                    }
                    // The picture is made on another thread from a copy, and a frame that comes while it is busy is not
                    // shown, so drawing never delays the camera's frames.
                    if (preview != null && drawing.IsCompleted && clock.Elapsed - lastPreview > TimeSpan.FromMilliseconds(16))
                    {
                        lastPreview = clock.Elapsed;
                        var frame = new byte[used];
                        device.Copy(buffers[index].At, frame, used);
                        double[]? copy = null;
                        if (latest == null || clock.Elapsed - latestAt >= TimeSpan.FromMilliseconds(CameraFrameAnalysis.LiveEveryMs(times.Count)))
                        {
                            copy = [.. times];
                            latestAt = clock.Elapsed;
                        }
                        drawing = Task.Run(() =>
                        {
                            // Worked out away from the capture thread, so a long run never holds up the camera's frames.
                            if (copy != null)
                            {
                                latest = CameraFrameAnalysis.Live(copy);
                            }
                            var live = latest;
                            var picture = wire is "MJPG" or "JPEG"
                                ? decodeJpeg(frame, frame.Length)
                                : LinuxCameraPicture.From(wire, frame, frame.Length, width, height, rowBytes);
                            if (picture != null)
                            {
                                preview(picture with { Live = live });
                            }
                        });
                    }
                }
                Check(device.Ioctl(V4l2.Queue, buffer), allow: V4l2.NoDevice);
            }
        }
        finally
        {
            _ = device.Ioctl(V4l2.StreamOff, type);
            foreach (var (at, length) in buffers)
            {
                device.Unmap(at, length);
            }
            _ = device.Ioctl(V4l2.RequestBuffers, V4l2.Data(20, (4, Capture), (8, MemoryMapped)));
        }
        return CameraFrameAnalysis.Analyze(times, width, height) with { Format = wire };
    }

    private static byte[] Buffer(uint index) => V4l2.Data(88, (0, index), (4, Capture), (60, MemoryMapped));

    private static void Check(int error, int allow = 0)
    {
        if (error != 0 && error != allow)
        {
            throw Failure(error);
        }
    }

    private static InvalidOperationException Failure(int error) => new(error switch
    {
        V4l2.Busy => "the camera is in use",
        V4l2.PermissionDenied => "the camera is not allowed (your user may need to be in the \"video\" group)",
        V4l2.NoDevice or 2 => "the camera was not found",
        _ => $"the camera could not be read (error {error})",
    });
}
