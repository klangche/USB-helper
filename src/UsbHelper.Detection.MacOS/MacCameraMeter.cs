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
    private const string System = "/usr/lib/libSystem.B.dylib";

    // One run at a time: the callback has no other way to reach its list.
    private static readonly Lock RunLock = new();
    private static readonly List<double> Times = [];
    private static readonly Stopwatch Clock = new();
    private static int width;
    private static int height;
    private static IntPtr counterClass;

    /// <summary>Counts frames for <paramref name="seconds"/>; <paramref name="id"/> is the camera's unique ID, <paramref name="size"/> an optional picture size.</summary>
    public static async Task<CameraMeasurement> MeasureAsync(string id, (int Width, int Height)? size, double seconds, CancellationToken cancel)
    {
        NativeLibrary.Load(AvFoundation);
        var video = Send(GetClass("NSString"), Selector("stringWithUTF8String:"), "vide");
        // 0 not asked yet (the session start asks), 3 allowed; 1 restricted and 2 denied cannot be fixed here.
        var status = (long)Send(GetClass("AVCaptureDevice"), Selector("authorizationStatusForMediaType:"), video);
        if (status is 1 or 2)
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
        // After the input is in the session: choosing a format by hand then makes the session keep it. Setting a session
        // preset instead raised an Objective-C exception, which .NET cannot catch (the app crashed, #881).
        if (size is { } wanted)
        {
            ChooseFormat(device, wanted);
        }
        var output = Send(Send(GetClass("AVCaptureVideoDataOutput"), Selector("alloc")), Selector("init"));
        var counter = Send(Send(CounterClass(), Selector("alloc")), Selector("init"));
        var queue = dispatch_queue_create("usb-helper.camera", IntPtr.Zero);
        Send(output, Selector("setSampleBufferDelegate:queue:"), counter, queue);
        if (!Yes(Send(session, Selector("canAddOutput:"), output)))
        {
            throw new InvalidOperationException("the camera could not be read");
        }
        Send(session, Selector("addOutput:"), output);
        lock (RunLock)
        {
            Times.Clear();
            width = 0;
            height = 0;
            Clock.Restart();
        }
        Send(session, Selector("startRunning"));
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(seconds), cancel);
        }
        finally
        {
            Send(session, Selector("stopRunning"));
        }
        lock (RunLock)
        {
            return CameraFrameAnalysis.Analyze(Times, width, height);
        }
    }

    // An Objective-C BOOL is one byte; the rest of the register is not defined.
    private static bool Yes(IntPtr result) => (result.ToInt64() & 0xFF) != 0;

    private static void ChooseFormat(IntPtr device, (int Width, int Height) wanted)
    {
        var formats = Send(device, Selector("formats"));
        var count = (long)Send(formats, Selector("count"));
        for (long index = 0; index < count; index++)
        {
            var format = Send(formats, Selector("objectAtIndex:"), (nuint)index);
            var packed = CMVideoFormatDescriptionGetDimensions(Send(format, Selector("formatDescription")));
            if ((int)(packed & 0xFFFFFFFF) == wanted.Width && (int)(packed >> 32) == wanted.Height)
            {
                if (Yes(Send(device, Selector("lockForConfiguration:"), IntPtr.Zero)))
                {
                    Send(device, Selector("setActiveFormat:"), format);
                    Send(device, Selector("unlockForConfiguration"));
                }
                return;
            }
        }
    }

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
        objc_registerClassPair(made);
        return counterClass = made;
    }

    [UnmanagedCallersOnly]
    private static void OnFrame(IntPtr self, IntPtr command, IntPtr output, IntPtr sampleBuffer, IntPtr connection)
    {
        var packed = CMVideoFormatDescriptionGetDimensions(CMSampleBufferGetFormatDescription(sampleBuffer));
        lock (RunLock)
        {
            Times.Add(Clock.Elapsed.TotalSeconds);
            width = (int)(packed & 0xFFFFFFFF);
            height = (int)(packed >> 32);
        }
    }

    [LibraryImport(CoreMedia)]
    private static partial IntPtr CMSampleBufferGetFormatDescription(IntPtr sampleBuffer);

    [LibraryImport(CoreMedia)]
    private static partial long CMVideoFormatDescriptionGetDimensions(IntPtr description);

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
