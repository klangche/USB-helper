using UsbHelper.Core.AvTest;
using UsbHelper.Detection.MacOS;

namespace UsbHelper.App.AvTest;

/// <summary>
/// The cameras of this computer with their sizes and frame rates (#872), read without opening any camera: Windows
/// through the Windows Runtime's device list and video profiles, macOS through AVFoundation, Linux through Video4Linux2. Empty where the system
/// lists none or cannot be asked.
/// </summary>
public static class CameraDevices
{
    public static async Task<IReadOnlyList<CameraDevice>> ListAsync()
    {
        try
        {
#if WINDOWS
            if (OperatingSystem.IsWindows())
            {
                return await WindowsCameras.ListAsync();
            }
#endif
            if (OperatingSystem.IsMacOS())
            {
                return await Task.Run(MacCameraReader.Read);
            }
            if (OperatingSystem.IsLinux())
            {
                return await Task.Run(UsbHelper.Detection.Linux.LinuxCameraReader.Read);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return [];
        }
        return [];
    }

    /// <summary>
    /// Opens the camera, at <paramref name="mode"/> when given, and counts its frames for <paramref name="seconds"/> (#876).
    /// Nothing is shown or saved. Throws with a plain reason when the camera cannot be opened (in use, no permission).
    /// </summary>
    public static async Task<CameraMeasurement> MeasureAsync(CameraDevice camera, CameraMode? mode, double seconds, Action<CameraPreview>? preview, CancellationToken cancel)
    {
#if WINDOWS
        if (OperatingSystem.IsWindows())
        {
            DeviceAccess.Require(DeviceAccess.Camera);
            return await WindowsCameras.MeasureAsync(camera, mode, seconds, preview, cancel);
        }
#endif
        if (OperatingSystem.IsMacOS())
        {
            return await MacCameraMeter.MeasureAsync(camera, mode, seconds, preview, cancel);
        }
        if (OperatingSystem.IsLinux())
        {
            return await UsbHelper.Detection.Linux.LinuxCameraMeter.MeasureAsync(
                camera.Id ?? throw new InvalidOperationException("the camera was not found"),
                mode == null ? null : (mode.Width, mode.Height),
                seconds,
                preview,
                DecodeJpeg,
                cancel);
        }
        throw new PlatformNotSupportedException();
    }

    // A motion-JPEG frame from a Linux camera as a small preview picture; null when it does not decode.
    internal static CameraPreview? DecodeJpeg(byte[] frame, int length)
    {
        using var data = SkiaSharp.SKData.CreateCopy(frame.AsSpan(0, length));
        using var codec = SkiaSharp.SKCodec.Create(data);
        if (codec == null)
        {
            return null;
        }
        using var bitmap = SkiaSharp.SKBitmap.Decode(codec, codec.Info.WithColorType(SkiaSharp.SKColorType.Bgra8888));
        return bitmap == null ? null : CameraPreview.Shrink(bitmap.GetPixelSpan(), bitmap.Width, bitmap.Height, bitmap.RowBytes);
    }
}

#if WINDOWS
[System.Runtime.Versioning.SupportedOSPlatform("windows10.0.17763.0")]
internal static class WindowsCameras
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, IReadOnlyList<CameraMode>> Profiles = new();

    public static async Task<IReadOnlyList<CameraDevice>> ListAsync()
    {
        var found = await Windows.Devices.Enumeration.DeviceInformation.FindAllAsync(Windows.Devices.Enumeration.DeviceClass.VideoCapture);
        var cameras = new List<CameraDevice>();
        // A camera that was unplugged is read again when it comes back.
        foreach (var gone in Profiles.Keys.Where(id => found.All(device => device.Id != id)).ToList())
        {
            Profiles.TryRemove(gone, out _);
        }
        foreach (var device in found)
        {
            // The sizes come from the camera once it has been opened (Learn). The system's profile list is not used: most
            // USB cameras have none, and it can leave out sizes the camera has.
            cameras.Add(new CameraDevice(device.Name, Profiles.GetValueOrDefault(device.Id) ?? [], device.Id));
        }
        return cameras;
    }

    public static async Task<CameraMeasurement> MeasureAsync(CameraDevice camera, CameraMode? mode, double seconds, Action<CameraPreview>? preview, CancellationToken cancel)
    {
        var groups = await Windows.Media.Capture.Frames.MediaFrameSourceGroup.FindAllAsync();
        var group = groups.FirstOrDefault(found => found.SourceInfos.Any(info => info.DeviceInformation?.Id == camera.Id))
            ?? throw new InvalidOperationException("the camera was not found");
        // Another window in front must not slow the camera test down.
        using var speed = new WindowsFullSpeed();
        // Shared, so another app keeps its picture. Only a size or rate the camera does not run now needs the camera to
        // itself, as Windows lets no one else change it; when another app holds it, it is read as it runs.
        var capture = await OpenAsync(group, Windows.Media.Capture.MediaCaptureSharingMode.SharedReadOnly);
        // Windows may have asked while it opened: an answer that comes after the camera was let go starts nothing.
        if (cancel.IsCancellationRequested)
        {
            capture.Dispose();
            cancel.ThrowIfCancellationRequested();
        }
        // What the camera ran before a size was set on it, to put back if it cannot run that size.
        Windows.Media.Capture.Frames.MediaFrameFormat? before = null;
        try
        {
        var source = Colour(capture);
        var format = mode == null ? null : Pick(source, mode);
        if (format != null && !Same(format, source.CurrentFormat))
        {
            capture.Dispose();
            try
            {
                capture = await OpenAsync(group, Windows.Media.Capture.MediaCaptureSharingMode.ExclusiveControl);
                source = Colour(capture);
                if (Pick(source, mode!) is { } wanted)
                {
                    var running = source.CurrentFormat;
                    await source.SetFormatAsync(wanted);
                    before = running;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                capture.Dispose();
                capture = await OpenAsync(group, Windows.Media.Capture.MediaCaptureSharingMode.SharedReadOnly);
                source = Colour(capture);
            }
        }
        Learn(camera.Id!, source);
        // The format on the wire (NV12, YUY2, MJPG...), as the camera is set now (#922).
        var wireFormat = source.CurrentFormat?.Subtype ?? "";
        var times = new List<double>();
        var width = 0;
        var height = 0;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        using var reader = await ReaderAsync(capture, source, wireFormat);
        var lastPreview = TimeSpan.Zero;
        var previewBusy = 0;
        // One buffer for the full picture, used again for every frame: only one picture is converted at a time.
        byte[] pixels = [];
        CameraLive? latest = null;
        var latestAt = TimeSpan.Zero;
        reader.FrameArrived += (sender, arrived) =>
        {
            var frame = sender.TryAcquireLatestFrame();
            var keep = false;
            try
            {
            if (frame?.VideoMediaFrame is { } video)
            {
                lock (times)
                {
                    // The camera's own capture time, not when the frame reached us; the same frame is never counted twice.
                    var at = (frame.SystemRelativeTime ?? clock.Elapsed).TotalSeconds;
                    if (times.Count == 0 || at > times[^1])
                    {
                        times.Add(at);
                    }
                    width = (int)video.VideoFormat.Width;
                    height = (int)video.VideoFormat.Height;
                }
                // Up to sixty pictures a second, shrunk, to the window (#922).
                // The measurement above is taken as the frame arrives. The picture is made on another thread from the held
                // frame, and a frame that comes while it is busy is not shown, so drawing can never delay or drop the
                // camera's frames (#922).
                if (preview != null && clock.Elapsed - lastPreview > TimeSpan.FromMilliseconds(16)
                    && Interlocked.Exchange(ref previewBusy, 1) == 0)
                {
                    // Each read of SoftwareBitmap is a hold of its own on the camera's buffer. It must be disposed, or the
                    // buffers run out and the camera's frames stall.
                    var bitmap = video.SoftwareBitmap;
                    if (bitmap == null)
                    {
                        Volatile.Write(ref previewBusy, 0);
                    }
                    else
                    {
                        lastPreview = clock.Elapsed;
                        keep = true;
                        var held = frame;
                        _ = Task.Run(() =>
                        {
                            try
                            {
                                using var converted = Windows.Graphics.Imaging.SoftwareBitmap.Convert(bitmap, Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8, Windows.Graphics.Imaging.BitmapAlphaMode.Ignore);
                                var size = converted.PixelWidth * converted.PixelHeight * 4;
                                if (pixels.Length != size)
                                {
                                    pixels = new byte[size];
                                }
                                converted.CopyToBuffer(System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions.AsBuffer(pixels));
                                // Worked out twice a second, from a copy, so a long run never holds up the camera's frames.
                                var live = latest;
                                if (live == null || clock.Elapsed - latestAt >= TimeSpan.FromMilliseconds(CameraFrameAnalysis.LiveEveryMs(times.Count)))
                                {
                                    double[] copy;
                                    lock (times)
                                    {
                                        copy = [.. times];
                                    }
                                    latest = live = CameraFrameAnalysis.Live(copy);
                                    latestAt = clock.Elapsed;
                                }
                                preview(CameraPreview.Shrink(pixels, converted.PixelWidth, converted.PixelHeight, converted.PixelWidth * 4)
                                    with { Live = live, CameraWidth = converted.PixelWidth, CameraHeight = converted.PixelHeight });
                            }
                            finally
                            {
                                bitmap.Dispose();
                                held.Dispose();
                                Volatile.Write(ref previewBusy, 0);
                            }
                        });
                    }
                }
            }
            }
            finally
            {
                if (!keep)
                {
                    frame?.Dispose();
                }
            }
        };
        if (await reader.StartAsync() != Windows.Media.Capture.Frames.MediaFrameReaderStartStatus.Success)
        {
            if (mode != null)
            {
                // The camera took the size but cannot run it: it is read as it runs by itself, and the window says so.
                reader.Dispose();
                if (before != null)
                {
                    try
                    {
                        await source.SetFormatAsync(before);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        // It stays as it is; the reading below says what it gives.
                    }
                }
                capture.Dispose();
                return await MeasureAsync(camera, null, seconds, preview, cancel);
            }
            throw new InvalidOperationException("the camera is in use or not allowed (Windows Settings, Privacy and security, Camera)");
        }
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(seconds), cancel);
        }
        catch (OperationCanceledException)
        {
            // Stopped early: what was measured up to then is still returned.
        }
        finally
        {
            await reader.StopAsync();
        }
        lock (times)
        {
            return CameraFrameAnalysis.Analyze(times, width, height) with { Format = wireFormat };
        }
        }
        finally
        {
            capture.Dispose();
        }
    }

    // A compressed format is decoded by Windows, or there is no picture to show; where it cannot, the frames are still counted.
    private static async Task<Windows.Media.Capture.Frames.MediaFrameReader> ReaderAsync(
        Windows.Media.Capture.MediaCapture capture, Windows.Media.Capture.Frames.MediaFrameSource source, string wireFormat)
    {
        if (wireFormat.ToUpperInvariant() is "MJPG" or "H264")
        {
            try
            {
                return await capture.CreateFrameReaderAsync(source, Windows.Media.MediaProperties.MediaEncodingSubtypes.Bgra8);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // No decoder for it: the plain reader below.
            }
        }
        return await capture.CreateFrameReaderAsync(source);
    }

    private static async Task<Windows.Media.Capture.MediaCapture> OpenAsync(
        Windows.Media.Capture.Frames.MediaFrameSourceGroup group, Windows.Media.Capture.MediaCaptureSharingMode sharing)
    {
        var capture = new Windows.Media.Capture.MediaCapture();
        try
        {
            await capture.InitializeAsync(new Windows.Media.Capture.MediaCaptureInitializationSettings
            {
                SourceGroup = group,
                SharingMode = sharing,
                StreamingCaptureMode = Windows.Media.Capture.StreamingCaptureMode.Video,
                MemoryPreference = Windows.Media.Capture.MediaCaptureMemoryPreference.Cpu,
            });
            return capture;
        }
        catch (UnauthorizedAccessException)
        {
            capture.Dispose();
            throw DeviceAccess.Denied(DeviceAccess.Camera);
        }
        catch
        {
            capture.Dispose();
            throw;
        }
    }

    // A camera can give several colour streams (preview, record): the one with the biggest size has its full list.
    private static Windows.Media.Capture.Frames.MediaFrameSource Colour(Windows.Media.Capture.MediaCapture capture) =>
        capture.FrameSources.Values
            .Where(found => found.Info.SourceKind == Windows.Media.Capture.Frames.MediaFrameSourceKind.Color)
            .OrderByDescending(found => found.SupportedFormats.Select(format => (long)format.VideoFormat.Width * format.VideoFormat.Height).DefaultIfEmpty().Max())
            .FirstOrDefault()
            ?? throw new InvalidOperationException("the camera gives no colour pictures");

    private static double Rate(Windows.Media.Capture.Frames.MediaFrameFormat format) =>
        Math.Round((double)format.FrameRate.Numerator / Math.Max(1, format.FrameRate.Denominator), 2);

    // The chosen size at the chosen rate's nearest format, or the fastest; the running kind first when several fit.
    private static Windows.Media.Capture.Frames.MediaFrameFormat? Pick(Windows.Media.Capture.Frames.MediaFrameSource source, CameraMode mode) =>
        source.SupportedFormats
            .Where(found => found.VideoFormat.Width == mode.Width && found.VideoFormat.Height == mode.Height)
            .OrderBy(found => mode.Rate is { } rate ? Math.Abs(Rate(found) - rate) : 0)
            .ThenByDescending(Rate)
            .ThenByDescending(found => found.Subtype == source.CurrentFormat?.Subtype)
            .FirstOrDefault();

    private static bool Same(Windows.Media.Capture.Frames.MediaFrameFormat one, Windows.Media.Capture.Frames.MediaFrameFormat? other) =>
        other != null && one.Subtype == other.Subtype && one.VideoFormat.Width == other.VideoFormat.Width
            && one.VideoFormat.Height == other.VideoFormat.Height && Rate(one) == Rate(other);

    // The open camera's own formats are its sizes; the device watch then shows them.
    private static void Learn(string id, Windows.Media.Capture.Frames.MediaFrameSource source)
    {
        var modes = CameraDevice.Summarize(source.SupportedFormats.Select(
            found => new CameraMode((int)found.VideoFormat.Width, (int)found.VideoFormat.Height, Rate(found))));
        if (modes.Count > 0)
        {
            Profiles[id] = modes;
        }
    }
}

/// <summary>
/// Keeps Windows from slowing the app down (power throttling, "efficiency mode") while a camera is read: a window that is
/// covered or in the background otherwise gets less processor, and late frames would look like dropped ones. The Mac side
/// does the same with an App Nap activity.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows10.0.17763.0")]
internal sealed class WindowsFullSpeed : IDisposable
{
    private const int ProcessPowerThrottling = 4;
    private const uint ExecutionSpeedAndTimers = 0x1 | 0x4;
    private static readonly Lock Gate = new();
    private static int open;

    public WindowsFullSpeed()
    {
        lock (Gate)
        {
            if (open++ == 0)
            {
                // Control both, state off: never throttled. Windows 10 knows only the first and may refuse the pair.
                if (!Set(ExecutionSpeedAndTimers))
                {
                    Set(0x1);
                }
            }
        }
    }

    public void Dispose()
    {
        lock (Gate)
        {
            if (--open == 0)
            {
                // Back to Windows' own choice.
                Set(0);
            }
        }
    }

    private static bool Set(uint control)
    {
        var state = new State { Version = 1, ControlMask = control, StateMask = 0 };
        return SetProcessInformation(GetCurrentProcess(), ProcessPowerThrottling, ref state, System.Runtime.InteropServices.Marshal.SizeOf<State>());
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct State
    {
        public uint Version;
        public uint ControlMask;
        public uint StateMask;
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool SetProcessInformation(IntPtr process, int informationClass, ref State information, int size);
}
#endif

/// <summary>Adapts <see cref="MacCameraMeter"/> to the camera test.</summary>
[System.Runtime.Versioning.SupportedOSPlatform("macos")]
internal static class MacCameraMeter
{
    public static Task<CameraMeasurement> MeasureAsync(CameraDevice camera, CameraMode? mode, double seconds, Action<CameraPreview>? preview, CancellationToken cancel) =>
        UsbHelper.Detection.MacOS.MacCameraMeter.MeasureAsync(
            camera.Id ?? throw new InvalidOperationException("the camera was not found"),
            mode == null ? null : (mode.Width, mode.Height),
            mode?.Rate ?? mode?.MaxFps,
            seconds,
            preview,
            cancel);
}
