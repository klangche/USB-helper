using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using UsbHelper.Core.AvTest;

namespace UsbHelper.Detection.MacOS;

/// <summary>
/// Lists the cameras with AVFoundation and the sizes and frame rates each says it supports (#872). It never opens a
/// camera, so macOS asks for no permission. A camera that cannot be read is left out, never guessed.
/// </summary>
[SupportedOSPlatform("macos")]
public static partial class MacCameraReader
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";
    private const string AvFoundation = "/System/Library/Frameworks/AVFoundation.framework/AVFoundation";
    private const string CoreMedia = "/System/Library/Frameworks/CoreMedia.framework/CoreMedia";

    /// <summary>The cameras the system lists now; empty when AVFoundation cannot be used.</summary>
    public static IReadOnlyList<CameraDevice> Read()
    {
        var pool = IntPtr.Zero;
        try
        {
            NativeLibrary.Load(AvFoundation);
            // The list is read every few seconds: what AVFoundation hands out is released each time.
            pool = objc_autoreleasePoolPush();
            var video = Send(GetClass("NSString"), Selector("stringWithUTF8String:"), "vide");
            var devices = Send(GetClass("AVCaptureDevice"), Selector("devicesWithMediaType:"), video);
            var cameras = new List<CameraDevice>();
            foreach (var device in Items(devices))
            {
                var name = Text(Send(device, Selector("localizedName")));
                if (name.Length == 0)
                {
                    continue;
                }
                var modes = new List<CameraMode>();
                foreach (var format in Items(Send(device, Selector("formats"))))
                {
                    var size = DimensionsOf(Send(format, Selector("formatDescription")));
                    var rates = Items(Send(format, Selector("videoSupportedFrameRateRanges")))
                        .Select(range => SendDouble(range, Selector("maxFrameRate"))).ToList();
                    modes.Add(new CameraMode(size.Width, size.Height, rates.DefaultIfEmpty(0).Max()) { Rates = rates });
                }
                cameras.Add(new CameraDevice(name, CameraDevice.Summarize(modes), Text(Send(device, Selector("uniqueID")))));
            }
            return cameras;
        }
        catch (Exception e) when (e is EntryPointNotFoundException or DllNotFoundException)
        {
            return [];
        }
        finally
        {
            if (pool != IntPtr.Zero)
            {
                objc_autoreleasePoolPop(pool);
            }
        }
    }

    [LibraryImport(ObjC)]
    private static partial IntPtr objc_autoreleasePoolPush();

    [LibraryImport(ObjC)]
    private static partial void objc_autoreleasePoolPop(IntPtr pool);

    private static IEnumerable<IntPtr> Items(IntPtr array)
    {
        if (array == IntPtr.Zero)
        {
            yield break;
        }
        var count = (long)Send(array, Selector("count"));
        for (long index = 0; index < count; index++)
        {
            yield return Send(array, Selector("objectAtIndex:"), (nuint)index);
        }
    }

    private static string Text(IntPtr text) =>
        text == IntPtr.Zero ? "" : Marshal.PtrToStringUTF8(Send(text, Selector("UTF8String"))) ?? "";

    // CMVideoDimensions is two Int32 returned together in one register: width in the low half, height in the high half.
    private static (int Width, int Height) DimensionsOf(IntPtr description)
    {
        if (description == IntPtr.Zero)
        {
            return (0, 0);
        }
        var packed = CMVideoFormatDescriptionGetDimensions(description);
        return ((int)(packed & 0xFFFFFFFF), (int)(packed >> 32));
    }

    [LibraryImport(CoreMedia)]
    private static partial long CMVideoFormatDescriptionGetDimensions(IntPtr description);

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
    private static partial IntPtr Send(IntPtr target, IntPtr selector, nuint index);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial double SendDouble(IntPtr target, IntPtr selector);
}
