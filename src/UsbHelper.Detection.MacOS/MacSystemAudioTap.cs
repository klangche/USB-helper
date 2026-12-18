using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace UsbHelper.Detection.MacOS;

/// <summary>
/// Listens to everything the Mac plays, through a Core Audio process tap (macOS 14.2 and later), and reports the loudest
/// sample of the left and right channel of each buffer. Nothing is kept. The system asks the person once for permission to
/// record system audio (NSAudioCaptureUsageDescription in Info.plist). Core Audio and Objective-C calls, in the same style as
/// <see cref="MacCameraMeter"/>.
/// </summary>
[SupportedOSPlatform("macos")]
public static partial class MacSystemAudioTap
{
    private const string CoreAudio = "/System/Library/Frameworks/CoreAudio.framework/CoreAudio";
    private const string ObjC = "/usr/lib/libobjc.A.dylib";

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int IoProc(uint device, IntPtr now, IntPtr input, IntPtr inputTime, IntPtr output, IntPtr outputTime, IntPtr client);

    /// <summary>True from macOS 14.2, the first with process taps.</summary>
    public static bool IsAvailable => OperatingSystem.IsMacOSVersionAtLeast(14, 2);

    /// <summary>Listens until <paramref name="cancel"/>; throws when the tap cannot be made (no permission, an old system).</summary>
    public static async Task ListenAsync(Action<float, float> level, CancellationToken cancel)
    {
        if (!IsAvailable)
        {
            throw new PlatformNotSupportedException("Listening to the Mac's sound needs macOS 14.2 or later.");
        }
        uint tap = 0, aggregate = 0;
        IntPtr procId = IntPtr.Zero;
        var proc = new IoProc((_, _, input, _, _, _, _) =>
        {
            ReadPeaks(input, level);
            return 0;
        });
        try
        {
            var description = objc_msgSend(objc_msgSend(objc_getClass("CATapDescription"), sel_registerName("alloc")), sel_registerName("initStereoGlobalTapButExcludeProcesses:"), NewArray());
            var uuid = objc_msgSend(objc_msgSend(description, sel_registerName("UUID")), sel_registerName("UUIDString"));
            Check(AudioHardwareCreateProcessTap(description, out tap), "tap");
            var tapEntry = Dictionary(["uid", "drift"], [uuid, Number(1)]);
            var settings = Dictionary(
                ["name", "uid", "private", "taps"],
                [CfString("USB-Helper listener"), CfString("com.klangche.usbhelper.listener." + Guid.NewGuid()), Number(1), Array(tapEntry)]);
            Check(AudioHardwareCreateAggregateDevice(settings, out aggregate), "device");
            Check(AudioDeviceCreateIOProcID(aggregate, proc, IntPtr.Zero, out procId), "callback");
            Check(AudioDeviceStart(aggregate, procId), "start");
            await Task.Delay(Timeout.Infinite, cancel).ConfigureAwait(false);
        }
        finally
        {
            if (aggregate != 0)
            {
                _ = AudioDeviceStop(aggregate, procId);
                if (procId != IntPtr.Zero)
                {
                    _ = AudioDeviceDestroyIOProcID(aggregate, procId);
                }
                _ = AudioHardwareDestroyAggregateDevice(aggregate);
            }
            if (tap != 0)
            {
                _ = AudioHardwareDestroyProcessTap(tap);
            }
            GC.KeepAlive(proc);
        }
    }

    private static void Check(int status, string what)
    {
        if (status != 0)
        {
            throw new InvalidOperationException($"Core Audio refused the {what} (status {status}); the permission to record system audio may be off.");
        }
    }

    // AudioBufferList: a count, then buffers of (channels, bytes, data). The tap delivers 32-bit float, interleaved or one buffer per channel.
    private static void ReadPeaks(IntPtr list, Action<float, float> level)
    {
        if (list == IntPtr.Zero)
        {
            return;
        }
        var count = Marshal.ReadInt32(list);
        float left = 0, right = 0;
        for (var index = 0; index < Math.Min(count, 2); index++)
        {
            var buffer = list + 8 + (index * 16);
            var channels = Marshal.ReadInt32(buffer);
            var bytes = Marshal.ReadInt32(buffer, 4);
            var data = Marshal.ReadIntPtr(buffer, 8);
            if (data == IntPtr.Zero || channels < 1)
            {
                continue;
            }
            var floats = new float[bytes / 4];
            Marshal.Copy(data, floats, 0, floats.Length);
            for (var i = 0; i < floats.Length; i++)
            {
                var peak = Math.Abs(floats[i]);
                var isRight = channels >= 2 ? (i % channels) == 1 : index == 1;
                if (isRight)
                {
                    right = Math.Max(right, peak);
                }
                else
                {
                    left = Math.Max(left, peak);
                }
            }
        }
        level(left, right);
    }

    private static IntPtr NewArray() => objc_msgSend(objc_getClass("NSArray"), sel_registerName("array"));

    private static IntPtr CfString(string text) => objc_msgSend(objc_getClass("NSString"), sel_registerName("stringWithUTF8String:"), text);

    private static IntPtr Number(int value) => objc_msgSend(objc_getClass("NSNumber"), sel_registerName("numberWithInt:"), value);

    private static IntPtr Array(IntPtr item)
    {
        IntPtr[] items = [item];
        return objc_msgSend(objc_getClass("NSArray"), sel_registerName("arrayWithObjects:count:"), items, (nuint)1);
    }

    private static IntPtr Dictionary(string[] keys, IntPtr[] values)
    {
        var keyObjects = keys.Select(CfString).ToArray();
        return objc_msgSend(objc_getClass("NSDictionary"), sel_registerName("dictionaryWithObjects:forKeys:count:"), values, keyObjects, (nuint)keys.Length);
    }

    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr objc_getClass(string name);

    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr sel_registerName(string name);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial IntPtr objc_msgSend(IntPtr receiver, IntPtr selector);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial IntPtr objc_msgSend(IntPtr receiver, IntPtr selector, IntPtr argument);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend", StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr objc_msgSend(IntPtr receiver, IntPtr selector, string argument);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial IntPtr objc_msgSend(IntPtr receiver, IntPtr selector, int argument);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial IntPtr objc_msgSend(IntPtr receiver, IntPtr selector, IntPtr[] items, nuint count);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial IntPtr objc_msgSend(IntPtr receiver, IntPtr selector, IntPtr[] values, IntPtr[] keys, nuint count);

    [LibraryImport(CoreAudio)]
    private static partial int AudioHardwareCreateProcessTap(IntPtr description, out uint tap);

    [LibraryImport(CoreAudio)]
    private static partial int AudioHardwareDestroyProcessTap(uint tap);

    [LibraryImport(CoreAudio)]
    private static partial int AudioHardwareCreateAggregateDevice(IntPtr description, out uint device);

    [LibraryImport(CoreAudio)]
    private static partial int AudioHardwareDestroyAggregateDevice(uint device);

    [LibraryImport(CoreAudio)]
    private static partial int AudioDeviceCreateIOProcID(uint device, IoProc proc, IntPtr client, out IntPtr procId);

    [LibraryImport(CoreAudio)]
    private static partial int AudioDeviceDestroyIOProcID(uint device, IntPtr procId);

    [LibraryImport(CoreAudio)]
    private static partial int AudioDeviceStart(uint device, IntPtr procId);

    [LibraryImport(CoreAudio)]
    private static partial int AudioDeviceStop(uint device, IntPtr procId);
}
