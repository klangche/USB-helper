using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace UsbHelper.Detection.MacOS;

/// <summary>
/// Asks macOS for camera or microphone access with its own system prompt, as a browser does (#885). The prompt shows
/// the text of <c>NSCameraUsageDescription</c> or <c>NSMicrophoneUsageDescription</c> from Info.plist, once; after an answer
/// macOS only reports it, and changing it is in System Settings, Privacy and Security.
/// </summary>
[SupportedOSPlatform("macos")]
public static partial class MacPermissions
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";
    private const string AvFoundation = "/System/Library/Frameworks/AVFoundation.framework/AVFoundation";
    private const string LibSystem = "/usr/lib/libSystem.B.dylib";

    // BLOCK_IS_GLOBAL: the block holds nothing from the caller, so it needs no copy or release.
    private const int BlockIsGlobal = 1 << 28;

    private static TaskCompletionSource<bool>? pending;

    /// <summary>The media type of the camera.</summary>
    public const string Camera = "vide";

    /// <summary>The media type of the microphone.</summary>
    public const string Microphone = "soun";

    /// <summary>
    /// True when access is allowed, asking once if it was never asked; false when denied or restricted (by the user or by
    /// a profile), or when macOS cannot be asked. Never throws for a refusal.
    /// </summary>
    public static async Task<bool> RequestAsync(string mediaType)
    {
        try
        {
            NativeLibrary.Load(AvFoundation);
            var type = Send(GetClass("NSString"), Selector("stringWithUTF8String:"), mediaType);
            var device = GetClass("AVCaptureDevice");
            // 0 not asked yet, 1 restricted, 2 denied, 3 allowed.
            var status = (long)Send(device, Selector("authorizationStatusForMediaType:"), type);
            if (status != 0)
            {
                return status == 3;
            }
            return await Ask(device, type);
        }
        catch (Exception e) when (e is EntryPointNotFoundException or DllNotFoundException)
        {
            return false;
        }
    }

    private static unsafe Task<bool> Ask(IntPtr device, IntPtr type)
    {
        var asked = pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var block = (long*)NativeMemory.AllocZeroed(32);
        var description = (long*)NativeMemory.AllocZeroed(16);
        // struct Block_descriptor: reserved (0), size of the block (32).
        description[1] = 32;
        delegate* unmanaged<IntPtr, byte, void> answer = &Answered;
        // struct Block_literal: isa (offset 0), flags and a reserved Int32 (8), invoke (16), descriptor (24), 32 bytes.
        block[0] = (long)NativeLibrary.GetExport(NativeLibrary.Load(LibSystem), "_NSConcreteGlobalBlock");
        block[1] = BlockIsGlobal;
        block[2] = (long)answer;
        block[3] = (long)description;
        SendWithBlock(device, Selector("requestAccessForMediaType:completionHandler:"), type, (IntPtr)block);
        return asked.Task;
    }

    [UnmanagedCallersOnly]
    private static void Answered(IntPtr block, byte granted) => pending?.TrySetResult(granted != 0);

    [LibraryImport(ObjC, EntryPoint = "objc_getClass", StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr GetClass(string name);

    [LibraryImport(ObjC, EntryPoint = "sel_registerName", StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr Selector(string name);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend", StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr Send(IntPtr target, IntPtr selector, string argument);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial IntPtr Send(IntPtr target, IntPtr selector, IntPtr argument);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial void SendWithBlock(IntPtr target, IntPtr selector, IntPtr type, IntPtr block);
}
