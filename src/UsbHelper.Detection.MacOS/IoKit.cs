using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace UsbHelper.Detection.MacOS;

/// <summary>The few IOKit and CoreFoundation calls needed to read the registry. All are read-only.</summary>
[SupportedOSPlatform("macos")]
internal static partial class IoKit
{
    private const string IoKitLib = "/System/Library/Frameworks/IOKit.framework/IOKit";
    private const string CoreFoundationLib = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const uint Utf8 = 0x08000100;
    private const int NumberSInt64Type = 4;

    [LibraryImport(IoKitLib)]
    public static partial uint IORegistryGetRootEntry(uint mainPort);

    [LibraryImport(IoKitLib, StringMarshalling = StringMarshalling.Utf8)]
    public static partial int IORegistryEntryGetChildIterator(uint entry, string plane, out uint iterator);

    [LibraryImport(IoKitLib)]
    public static partial uint IOIteratorNext(uint iterator);

    [LibraryImport(IoKitLib)]
    public static partial int IOObjectRelease(uint obj);

    [LibraryImport(IoKitLib, StringMarshalling = StringMarshalling.Utf8)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool IOObjectConformsTo(uint obj, string className);

    [LibraryImport(IoKitLib)]
    private static partial int IOObjectGetClass(uint obj, byte[] className);

    [LibraryImport(IoKitLib)]
    private static partial int IORegistryEntryGetName(uint entry, byte[] name);

    [LibraryImport(IoKitLib)]
    public static partial int IORegistryEntryGetRegistryEntryID(uint entry, out ulong entryId);

    [LibraryImport(IoKitLib, StringMarshalling = StringMarshalling.Utf8)]
    public static partial int IORegistryEntryGetParentEntry(uint entry, string plane, out uint parent);

    [LibraryImport(IoKitLib)]
    private static partial IntPtr IORegistryEntryCreateCFProperty(uint entry, IntPtr key, IntPtr allocator, uint options);

    [LibraryImport(CoreFoundationLib, StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr CFStringCreateWithCString(IntPtr allocator, string text, uint encoding);

    [LibraryImport(CoreFoundationLib)]
    private static partial nuint CFGetTypeID(IntPtr value);

    [LibraryImport(CoreFoundationLib)]
    private static partial nuint CFStringGetTypeID();

    [LibraryImport(CoreFoundationLib)]
    private static partial nuint CFNumberGetTypeID();

    [LibraryImport(CoreFoundationLib)]
    private static partial nuint CFBooleanGetTypeID();

    [LibraryImport(CoreFoundationLib)]
    private static partial nuint CFDataGetTypeID();

    [LibraryImport(CoreFoundationLib)]
    private static partial nint CFDataGetLength(IntPtr data);

    [LibraryImport(CoreFoundationLib)]
    private static partial void CFDataGetBytes(IntPtr data, CFRange range, [Out] byte[] buffer);

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct CFRange(nint location, nint length)
    {
        public readonly nint Location = location;
        public readonly nint Length = length;
    }

    // A data property longer than this is not read: the ids read as data (#645) are 4 bytes.
    private const int MaxDataLength = 16;

    [LibraryImport(CoreFoundationLib)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool CFNumberGetValue(IntPtr number, int type, out long value);

    [LibraryImport(CoreFoundationLib)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool CFBooleanGetValue(IntPtr value);

    [LibraryImport(CoreFoundationLib)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool CFStringGetCString(IntPtr text, byte[] buffer, nint size, uint encoding);

    [LibraryImport(CoreFoundationLib)]
    private static partial void CFRelease(IntPtr value);

    public const string FirstMatchNotification = "IOServiceFirstMatch";
    public const string TerminatedNotification = "IOServiceTerminate";

    [LibraryImport(IoKitLib)]
    public static partial IntPtr IONotificationPortCreate(uint mainPort);

    [LibraryImport(IoKitLib)]
    public static partial void IONotificationPortDestroy(IntPtr port);

    [LibraryImport(IoKitLib)]
    public static partial IntPtr IONotificationPortGetRunLoopSource(IntPtr port);

    [LibraryImport(IoKitLib, StringMarshalling = StringMarshalling.Utf8)]
    public static partial IntPtr IOServiceMatching(string className);

    /// <summary>Every registered service matching; IOKit takes over <paramref name="matching"/>.</summary>
    [LibraryImport(IoKitLib)]
    public static partial int IOServiceGetMatchingServices(uint mainPort, IntPtr matching, out uint iterator);

    [LibraryImport(CoreFoundationLib)]
    private static partial nuint CFDictionaryGetTypeID();

    [LibraryImport(CoreFoundationLib)]
    private static partial nint CFDictionaryGetCount(IntPtr dictionary);

    [LibraryImport(CoreFoundationLib)]
    private static partial void CFDictionaryGetKeysAndValues(IntPtr dictionary, [Out] IntPtr[] keys, [Out] IntPtr[] values);

    [LibraryImport(IoKitLib, EntryPoint = "IOServiceAddMatchingNotification", StringMarshalling = StringMarshalling.Utf8)]
    private static unsafe partial int IOServiceAddMatchingNotification(
        IntPtr port, string type, IntPtr matching, delegate* unmanaged<IntPtr, uint, void> callback, IntPtr refcon, out uint iterator);

    /// <summary>Registers the callback; IOKit takes over <paramref name="matching"/>.</summary>
    public static unsafe int AddNotification(IntPtr port, string type, IntPtr matching, IntPtr refcon, out uint iterator) =>
        IOServiceAddMatchingNotification(port, type, matching, IoKitNotificationSource.CallbackPointer, refcon, out iterator);

    [LibraryImport(CoreFoundationLib)]
    private static partial IntPtr CFRunLoopGetCurrent();

    [LibraryImport(CoreFoundationLib)]
    private static partial void CFRunLoopAddSource(IntPtr loop, IntPtr source, IntPtr mode);

    [LibraryImport(CoreFoundationLib)]
    private static partial void CFRunLoopRemoveSource(IntPtr loop, IntPtr source, IntPtr mode);

    [LibraryImport(CoreFoundationLib)]
    private static partial int CFRunLoopRunInMode(IntPtr mode, double seconds, [MarshalAs(UnmanagedType.U1)] bool returnAfterSourceHandled);

    private static readonly IntPtr DefaultMode = CFStringCreateWithCString(IntPtr.Zero, "kCFRunLoopDefaultMode", Utf8);

    public static void AddToCurrentRunLoop(IntPtr source) => CFRunLoopAddSource(CFRunLoopGetCurrent(), source, DefaultMode);

    public static void RemoveFromCurrentRunLoop(IntPtr source) => CFRunLoopRemoveSource(CFRunLoopGetCurrent(), source, DefaultMode);

    public static void RunCurrentLoop(double seconds) => CFRunLoopRunInMode(DefaultMode, seconds, false);

    public static string? ClassName(uint entry) => CName(buffer => IOObjectGetClass(entry, buffer));

    public static string? EntryName(uint entry) => CName(buffer => IORegistryEntryGetName(entry, buffer));

    private static string? CName(Func<byte[], int> read)
    {
        var buffer = new byte[128];
        if (read(buffer) != 0)
        {
            return null;
        }

        var length = Array.IndexOf(buffer, (byte)0);
        return Encoding.UTF8.GetString(buffer, 0, length < 0 ? buffer.Length : length);
    }

    /// <summary>
    /// The whole-number values of a dictionary property, by key (an IOBlockStorageDriver's "Statistics", #586); null when
    /// the entry has none or it is not a dictionary. Other values in it are left out.
    /// </summary>
    public static Dictionary<string, long>? NumberDictionary(uint entry, string key)
    {
        var cfKey = CFStringCreateWithCString(IntPtr.Zero, key, Utf8);
        if (cfKey == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            var value = IORegistryEntryCreateCFProperty(entry, cfKey, IntPtr.Zero, 0);
            if (value == IntPtr.Zero)
            {
                return null;
            }

            try
            {
                if (CFGetTypeID(value) != CFDictionaryGetTypeID())
                {
                    return null;
                }

                var count = (int)CFDictionaryGetCount(value);
                var keys = new IntPtr[count];
                var values = new IntPtr[count];
                CFDictionaryGetKeysAndValues(value, keys, values);
                var numbers = new Dictionary<string, long>();
                for (var index = 0; index < count; index++)
                {
                    var buffer = new byte[256];
                    if (CFGetTypeID(keys[index]) == CFStringGetTypeID() && CFGetTypeID(values[index]) == CFNumberGetTypeID()
                        && CFStringGetCString(keys[index], buffer, buffer.Length, Utf8)
                        && CFNumberGetValue(values[index], NumberSInt64Type, out var number))
                    {
                        numbers[Encoding.UTF8.GetString(buffer, 0, Math.Max(0, Array.IndexOf(buffer, (byte)0)))] = number;
                    }
                }

                return numbers;
            }
            finally
            {
                CFRelease(value);
            }
        }
        finally
        {
            CFRelease(cfKey);
        }
    }

    /// <summary>
    /// A number, string or boolean property, or short data as bytes (a PCI device's "vendor-id", #645); null when the
    /// entry has none, or it has another type or longer data.
    /// </summary>
    public static object? Property(uint entry, string key)
    {
        var cfKey = CFStringCreateWithCString(IntPtr.Zero, key, Utf8);
        if (cfKey == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            var value = IORegistryEntryCreateCFProperty(entry, cfKey, IntPtr.Zero, 0);
            if (value == IntPtr.Zero)
            {
                return null;
            }

            try
            {
                var type = CFGetTypeID(value);
                if (type == CFNumberGetTypeID())
                {
                    return CFNumberGetValue(value, NumberSInt64Type, out var number) ? number : null;
                }

                if (type == CFBooleanGetTypeID())
                {
                    return CFBooleanGetValue(value);
                }

                if (type == CFStringGetTypeID())
                {
                    var buffer = new byte[1024];
                    if (!CFStringGetCString(value, buffer, buffer.Length, Utf8))
                    {
                        return null;
                    }

                    return Encoding.UTF8.GetString(buffer, 0, Array.IndexOf(buffer, (byte)0));
                }

                if (type == CFDataGetTypeID() && CFDataGetLength(value) is var length and > 0 and <= MaxDataLength)
                {
                    var bytes = new byte[length];
                    CFDataGetBytes(value, new CFRange(0, length), bytes);
                    return bytes;
                }

                return null;
            }
            finally
            {
                CFRelease(value);
            }
        }
        finally
        {
            CFRelease(cfKey);
        }
    }
}
