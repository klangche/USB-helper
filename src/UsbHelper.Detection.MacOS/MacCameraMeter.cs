using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using UsbHelper.Core.AvTest;

namespace UsbHelper.Detection.MacOS;

/// <summary>
/// Opens a camera with an AVFoundation capture session and counts its frames (#876). Nothing is shown or saved. macOS
/// asks for permission the first time: the Info.plist text says why. The frame callback is a small Objective-C class
/// made at run time, because AVFoundation delivers frames to a delegate object.
/// </summary>
[SupportedOSPlatform("macos")]
public static partial class MacCameraMeter
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";
    private const string AvFoundation = "/System/Library/Frameworks/AVFoundation.framework/AVFoundation";
    private const string CoreMedia = "/System/Library/Frameworks/CoreMedia.framework/CoreMedia";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const string System = "/usr/lib/libSystem.B.dylib";

    // One run at a time: the callback has no other way to reach its list.
    private static readonly Lock RunLock = new();
    private static readonly List<double> Times = [];
    private static readonly Stopwatch Clock = new();
    private static int width;
    private static int height;
    private static IntPtr counterClass;
    private static Action<CameraPreview>? previewSink;
    private static int cameraSizeWidth;
    private static int cameraSizeHeight;
    private const int PreviewWidth = 640;
    private static long lastPreview;
    private static CameraLive? latest;
    private static long latestAt;

    /// <summary>Counts frames for <paramref name="seconds"/>; <paramref name="id"/> is the camera's unique ID, <paramref name="size"/> an optional picture size.</summary>
    public static async Task<CameraMeasurement> MeasureAsync(
        string id, (int Width, int Height)? size, double? rate, double seconds, Action<CameraPreview>? preview, CancellationToken cancel)
    {
        // Another window in front must not nap the app while the camera is read: late frames would look like dropped ones.
        using var awake = MacAppActivity.Begin("Testing the camera");
        NativeLibrary.Load(AvFoundation);
        // macOS's own prompt, once; a refusal is a plain message, not a crash.
        if (!await MacPermissions.RequestAsync(MacPermissions.Camera))
        {
            throw new InvalidOperationException("the camera is not allowed (System Settings, Privacy and Security, Camera)");
        }
        var device = Send(GetClass("AVCaptureDevice"), Selector("deviceWithUniqueID:"), Send(GetClass("NSString"), Selector("stringWithUTF8String:"), id));
        if (device == IntPtr.Zero)
        {
            throw new InvalidOperationException("the camera was not found");
        }
        var session = Send(Send(GetClass("AVCaptureSession"), Selector("alloc")), Selector("init"));
        var input = Send(GetClass("AVCaptureDeviceInput"), Selector("deviceInputWithDevice:error:"), device, IntPtr.Zero);
        if (input == IntPtr.Zero)
        {
            throw new InvalidOperationException("the camera could not be opened");
        }
        // An Objective-C exception cannot be caught here and ends the app, so ask first.
        if (!Yes(Send(session, Selector("canAddInput:"), input)))
        {
            throw new InvalidOperationException("the camera could not be opened");
        }
        Send(session, Selector("addInput:"), input);
        var output = Send(Send(GetClass("AVCaptureVideoDataOutput"), Selector("alloc")), Selector("init"));
        var counter = Send(Send(CounterClass(), Selector("alloc")), Selector("init"));
        var queue = dispatch_queue_create("usb-helper.camera", IntPtr.Zero);
        // Choosing a format by hand (setting a session preset raised an Objective-C exception, which .NET cannot catch,
        // #881). macOS has no "input priority" preset: the session puts its own format and rate back when it starts,
        // unless the camera stays locked for configuration until it is running (#1237: 4K at 30 fps ran at 60).
        var locked = size is { } wanted && ChooseFormat(device, wanted, rate);
        // 32-bit BGRA pictures, every camera can give them, so the preview needs no conversion. Scaled down to preview
        // size by the system: converting every 4K frame at full size made the picture lag and slowed the frame rate being
        // measured. The size reported is the camera's own, read from its active format.
        var (cameraWidth, cameraHeight, _) = ActiveFormat(device);
        var settings = Send(Send(GetClass("NSMutableDictionary"), Selector("alloc")), Selector("init"));
        void Setting(string key, int value) => Send(settings, Selector("setObject:forKey:"),
            Send(GetClass("NSNumber"), Selector("numberWithInt:"), (nuint)value),
            Send(GetClass("NSString"), Selector("stringWithUTF8String:"), key));
        Setting("PixelFormatType", BgraFormat);
        if (cameraWidth > PreviewWidth && cameraHeight > 0)
        {
            Setting("Width", PreviewWidth);
            Setting("Height", Math.Max(2, cameraHeight * PreviewWidth / cameraWidth / 2 * 2));
        }
        Send(output, Selector("setVideoSettings:"), settings);
        Send(output, Selector("setSampleBufferDelegate:queue:"), counter, queue);
        if (!Yes(Send(session, Selector("canAddOutput:"), output)))
        {
            if (locked)
            {
                Send(device, Selector("unlockForConfiguration"));
            }
            throw new InvalidOperationException("the camera could not be read");
        }
        Send(session, Selector("addOutput:"), output);
        lock (RunLock)
        {
            Times.Clear();
            width = 0;
            height = 0;
            cameraSizeWidth = cameraWidth;
            cameraSizeHeight = cameraHeight;
            Clock.Restart();
            previewSink = preview;
            lastPreview = 0;
            latest = null;
        }
        Send(session, Selector("startRunning"));
        if (locked)
        {
            Send(device, Selector("unlockForConfiguration"));
        }
        // What the camera really runs, whatever was asked for: this is what gets reported.
        var (runningWidth, runningHeight, runningFormat) = ActiveFormat(device);
        lock (RunLock)
        {
            cameraSizeWidth = runningWidth;
            cameraSizeHeight = runningHeight;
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
            Send(session, Selector("stopRunning"));
            lock (RunLock)
            {
                previewSink = null;
            }
        }
        lock (RunLock)
        {
            return CameraFrameAnalysis.Analyze(Times, width, height) with { Format = runningFormat };
        }
    }

    // An Objective-C BOOL is one byte; the rest of the register is not defined.
    private static bool Yes(IntPtr result) => (result.ToInt64() & 0xFF) != 0;

    // The camera's current size and the format on the wire (YUY2, MJPEG...), before the system turns it into the
    // pictures counted here (#922).
    private static (int Width, int Height, string Format) ActiveFormat(IntPtr device)
    {
        var description = Send(Send(device, Selector("activeFormat")), Selector("formatDescription"));
        var packed = CMVideoFormatDescriptionGetDimensions(description);
        return ((int)(packed & 0xFFFFFFFF), (int)(packed >> 32), CameraBandwidth.FourCc(CMFormatDescriptionGetMediaSubType(description)));
    }

    // Picks the first format of the size (with a rate, the first that lists it) and sets the camera to it. True means the
    // camera is still locked for configuration: the caller unlocks it once the session runs. The duration set is the
    // range's own: one the camera does not list raises an Objective-C exception that ends the app.
    private static bool ChooseFormat(IntPtr device, (int Width, int Height) wanted, double? rate)
    {
        var formats = Send(device, Selector("formats"));
        var count = (long)Send(formats, Selector("count"));
        for (long index = 0; index < count; index++)
        {
            var format = Send(formats, Selector("objectAtIndex:"), (nuint)index);
            var packed = CMVideoFormatDescriptionGetDimensions(Send(format, Selector("formatDescription")));
            if ((int)(packed & 0xFFFFFFFF) != wanted.Width || (int)(packed >> 32) != wanted.Height)
            {
                continue;
            }
            var range = rate is { } asked ? RangeAt(format, asked) : IntPtr.Zero;
            if (rate != null && range == IntPtr.Zero)
            {
                continue;
            }
            if (Yes(Send(device, Selector("lockForConfiguration:"), IntPtr.Zero)))
            {
                Send(device, Selector("setActiveFormat:"), format);
                if (range != IntPtr.Zero)
                {
                    var duration = MinFrameDuration(range);
                    Send(device, Selector("setActiveVideoMinFrameDuration:"), duration);
                    Send(device, Selector("setActiveVideoMaxFrameDuration:"), duration);
                }
                return true;
            }
            return false;
        }
        return false;
    }

    private static IntPtr RangeAt(IntPtr format, double rate)
    {
        var ranges = Send(format, Selector("videoSupportedFrameRateRanges"));
        var count = (long)Send(ranges, Selector("count"));
        for (long index = 0; index < count; index++)
        {
            var range = Send(ranges, Selector("objectAtIndex:"), (nuint)index);
            if (Math.Abs(SendDouble(range, Selector("maxFrameRate")) - rate) < 0.01)
            {
                return range;
            }
        }
        return IntPtr.Zero;
    }

    // A CMTime is too large to come back in registers: Intel Macs return it through objc_msgSend_stret.
    private static CMTime MinFrameDuration(IntPtr range)
    {
        if (RuntimeInformation.ProcessArchitecture != Architecture.X64)
        {
            return SendTime(range, Selector("minFrameDuration"));
        }
        SendTimeIntel(out var duration, range, Selector("minFrameDuration"));
        return duration;
    }

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial double SendDouble(IntPtr target, IntPtr selector);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial CMTime SendTime(IntPtr target, IntPtr selector);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend_stret")]
    private static partial void SendTimeIntel(out CMTime result, IntPtr target, IntPtr selector);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial IntPtr Send(IntPtr target, IntPtr selector, CMTime time);

    // The delegate class, made once: it only has the one method AVFoundation calls for each frame.
    private static unsafe IntPtr CounterClass()
    {
        if (counterClass != IntPtr.Zero)
        {
            return counterClass;
        }
        var made = objc_allocateClassPair(GetClass("NSObject"), "UsbHelperFrameCounter", 0);
        delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, void> callback = &OnFrame;
        class_addMethod(made, Selector("captureOutput:didOutputSampleBuffer:fromConnection:"), (IntPtr)callback, "v@:@@@");
        delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, void> late = &OnLateFrame;
        class_addMethod(made, Selector("captureOutput:didDropSampleBuffer:fromConnection:"), (IntPtr)late, "v@:@@@");
        objc_registerClassPair(made);
        return counterClass = made;
    }

    [UnmanagedCallersOnly]
    private static void OnFrame(IntPtr self, IntPtr command, IntPtr output, IntPtr sampleBuffer, IntPtr connection)
    {
        var packed = CMVideoFormatDescriptionGetDimensions(CMSampleBufferGetFormatDescription(sampleBuffer));
        lock (RunLock)
        {
            Count(sampleBuffer);
            // The frames may be scaled for the preview; the size reported is the camera's own.
            width = cameraSizeWidth != 0 ? cameraSizeWidth : (int)(packed & 0xFFFFFFFF);
            height = cameraSizeWidth != 0 ? cameraSizeHeight : (int)(packed >> 32);
        }
        PreviewOf(sampleBuffer);
    }

    // A frame the camera delivered but this app was too busy to take: macOS reports it here. It reached the computer, so
    // it counts as received and never as one the camera or the USB link dropped.
    [UnmanagedCallersOnly]
    private static void OnLateFrame(IntPtr self, IntPtr command, IntPtr output, IntPtr sampleBuffer, IntPtr connection)
    {
        lock (RunLock)
        {
            Count(sampleBuffer);
        }
    }

    // The camera's own capture time, not when the frame reached us: frames held up while the app was in the background
    // arrive bunched together, and their arrival times say nothing about the camera. Call with RunLock held.
    private static void Count(IntPtr sampleBuffer)
    {
        var stamp = CMSampleBufferGetPresentationTimeStamp(sampleBuffer);
        var at = (stamp.Flags & 1) != 0 && stamp.Timescale > 0 ? (double)stamp.Value / stamp.Timescale : Clock.Elapsed.TotalSeconds;
        if (Times.Count == 0 || at > Times[^1])
        {
            Times.Add(at);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CMTime
    {
        public long Value;
        public int Timescale;
        public uint Flags;
        public long Epoch;
    }

    [LibraryImport(CoreMedia)]
    private static partial CMTime CMSampleBufferGetPresentationTimeStamp(IntPtr sampleBuffer);

    private static int previewBusy;

    // The measurement is taken the moment a frame arrives (OnFrame). The picture is made on another thread, from the
    // frame held for the purpose, and a frame that comes while it is still busy is not shown: how fast the window
    // draws can never hold up the camera's queue or make a healthy camera look like it drops frames (#922).
    private static void PreviewOf(IntPtr sampleBuffer)
    {
        Action<CameraPreview>? sink;
        lock (RunLock)
        {
            sink = previewSink;
            var now = Clock.ElapsedMilliseconds;
            if (sink == null || now - lastPreview < 16)
            {
                return;
            }
            lastPreview = now;
        }
        if (Interlocked.Exchange(ref previewBusy, 1) == 1)
        {
            return;
        }
        CFRetain(sampleBuffer);
        _ = Task.Run(() =>
        {
            try
            {
                MakePreview(sampleBuffer, sink);
            }
            finally
            {
                CFRelease(sampleBuffer);
                Volatile.Write(ref previewBusy, 0);
            }
        });
    }

    private static unsafe void MakePreview(IntPtr sampleBuffer, Action<CameraPreview> sink)
    {
        var image = CMSampleBufferGetImageBuffer(sampleBuffer);
        if (image == IntPtr.Zero || CVPixelBufferLockBaseAddress(image, 1) != 0)
        {
            return;
        }
        try
        {
            var pixelsWide = (int)CVPixelBufferGetWidth(image);
            var pixelsHigh = (int)CVPixelBufferGetHeight(image);
            var rowBytes = (int)CVPixelBufferGetBytesPerRow(image);
            var baseAddress = CVPixelBufferGetBaseAddress(image);
            if (baseAddress != IntPtr.Zero)
            {
                // Worked out twice a second, from a copy, so a long run never holds up the camera's frames.
                var live = latest;
                if (live == null || Clock.ElapsedMilliseconds - latestAt >= CameraFrameAnalysis.LiveEveryMs(Times.Count))
                {
                    double[] copy;
                    lock (RunLock)
                    {
                        copy = [.. Times];
                    }
                    latest = live = CameraFrameAnalysis.Live(copy);
                    latestAt = Clock.ElapsedMilliseconds;
                }
                sink(CameraPreview.Shrink(new ReadOnlySpan<byte>((void*)baseAddress, rowBytes * pixelsHigh), pixelsWide, pixelsHigh, rowBytes) with { Live = live, CameraWidth = cameraSizeWidth, CameraHeight = cameraSizeHeight });
            }
        }
        finally
        {
            CVPixelBufferUnlockBaseAddress(image, 1);
        }
    }

    [LibraryImport(CoreFoundation)]
    private static partial IntPtr CFRetain(IntPtr value);

    [LibraryImport(CoreFoundation)]
    private static partial void CFRelease(IntPtr value);

    // 'BGRA', kCVPixelFormatType_32BGRA.
    private const int BgraFormat = 0x42475241;

    private const string CoreVideo = "/System/Library/Frameworks/CoreVideo.framework/CoreVideo";

    [LibraryImport(CoreMedia)]
    private static partial IntPtr CMSampleBufferGetImageBuffer(IntPtr sampleBuffer);

    [LibraryImport(CoreVideo)]
    private static partial int CVPixelBufferLockBaseAddress(IntPtr buffer, ulong flags);

    [LibraryImport(CoreVideo)]
    private static partial int CVPixelBufferUnlockBaseAddress(IntPtr buffer, ulong flags);

    [LibraryImport(CoreVideo)]
    private static partial IntPtr CVPixelBufferGetBaseAddress(IntPtr buffer);

    [LibraryImport(CoreVideo)]
    private static partial nuint CVPixelBufferGetBytesPerRow(IntPtr buffer);

    [LibraryImport(CoreVideo)]
    private static partial nuint CVPixelBufferGetWidth(IntPtr buffer);

    [LibraryImport(CoreVideo)]
    private static partial nuint CVPixelBufferGetHeight(IntPtr buffer);

    [LibraryImport(CoreMedia)]
    private static partial IntPtr CMSampleBufferGetFormatDescription(IntPtr sampleBuffer);

    [LibraryImport(CoreMedia)]
    private static partial long CMVideoFormatDescriptionGetDimensions(IntPtr description);

    [LibraryImport(CoreMedia)]
    private static partial uint CMFormatDescriptionGetMediaSubType(IntPtr description);

    [LibraryImport(System, StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr dispatch_queue_create(string label, IntPtr attributes);

    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr objc_allocateClassPair(IntPtr superclass, string name, nuint extraBytes);

    [LibraryImport(ObjC)]
    private static partial void objc_registerClassPair(IntPtr cls);

    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool class_addMethod(IntPtr cls, IntPtr selector, IntPtr implementation, string types);

    [LibraryImport(ObjC, EntryPoint = "objc_getClass", StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr GetClass(string name);

    [LibraryImport(ObjC, EntryPoint = "sel_registerName", StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr Selector(string name);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial IntPtr Send(IntPtr target, IntPtr selector);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend", StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr Send(IntPtr target, IntPtr selector, string argument);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial IntPtr Send(IntPtr target, IntPtr selector, IntPtr argument);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial IntPtr Send(IntPtr target, IntPtr selector, IntPtr first, IntPtr second);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial IntPtr Send(IntPtr target, IntPtr selector, nuint index);
}
