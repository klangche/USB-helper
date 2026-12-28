using System.Runtime.InteropServices;

namespace UsbHelper.Detection.MacOS;

/// <summary>
/// A USB device's first configuration descriptor, through IOUSBLib's GetConfigurationDescriptorPtr. macOS keeps the
/// descriptor itself, so the device is not opened or taken from its driver.
/// </summary>
internal static partial class IoKit
{
    // IOCFPlugIn.h and IOUSBLib.h.
    private static readonly Guid UsbDeviceUserClientType = new("9dc7b780-9ec0-11d4-a54f-000a27052861");
    private static readonly Guid PlugInInterface = new("c244e858-109c-11d4-91d4-0050e4c6426f");
    private static readonly Guid UsbDeviceInterface = new("5c8187d0-9ef3-11d4-8b45-000a27052861");

    // Places in the interfaces' function tables: IUNKNOWN_C_GUTS is reserved, QueryInterface, AddRef, Release.
    private const int QueryInterfaceSlot = 1;
    private const int ReleaseSlot = 3;
    private const int GetConfigurationDescriptorSlot = 21;

    [StructLayout(LayoutKind.Sequential)]
    private struct UuidBytes
    {
        public ulong First;
        public ulong Second;
    }

    [LibraryImport(CoreFoundationLib)]
    private static partial IntPtr CFUUIDCreateFromUUIDBytes(IntPtr allocator, UuidBytes bytes);

    [LibraryImport(IoKitLib)]
    private static partial int IOCreatePlugInInterfaceForService(uint service, IntPtr pluginType, IntPtr interfaceType, out IntPtr theInterface, out int score);

    // A CFUUID's bytes are in the order the UUID is written, which is Guid's big-endian form.
    private static UuidBytes Bytes(Guid uuid) => MemoryMarshal.Read<UuidBytes>(uuid.ToByteArray(bigEndian: true));

    [LibraryImport(IoKitLib)]
    private static partial IntPtr IORegistryEntryIDMatching(ulong entryId);

    [LibraryImport(IoKitLib)]
    private static partial uint IOServiceGetMatchingService(uint mainPort, IntPtr matching);

    /// <summary>The descriptor of the device with this registry entry id; null when it has left.</summary>
    public static byte[]? ConfigurationDescriptorOf(ulong entryId)
    {
        var device = IOServiceGetMatchingService(0, IORegistryEntryIDMatching(entryId)); // IOKit takes over the dictionary
        if (device == 0)
        {
            return null;
        }

        try
        {
            return ConfigurationDescriptor(device);
        }
        finally
        {
            IOObjectRelease(device);
        }
    }

    /// <summary>The whole descriptor, or null when macOS does not give it.</summary>
    public static unsafe byte[]? ConfigurationDescriptor(uint device)
    {
        var type = CFUUIDCreateFromUUIDBytes(IntPtr.Zero, Bytes(UsbDeviceUserClientType));
        var plugInType = CFUUIDCreateFromUUIDBytes(IntPtr.Zero, Bytes(PlugInInterface));
        try
        {
            if (IOCreatePlugInInterfaceForService(device, type, plugInType, out var plugIn, out _) != 0 || plugIn == IntPtr.Zero)
            {
                return null;
            }

            IntPtr usb;
            var plugInTable = *(IntPtr**)plugIn;
            var queried = ((delegate* unmanaged<IntPtr, UuidBytes, IntPtr*, int>)plugInTable[QueryInterfaceSlot])(plugIn, Bytes(UsbDeviceInterface), &usb);
            ((delegate* unmanaged<IntPtr, uint>)plugInTable[ReleaseSlot])(plugIn);
            if (queried != 0 || usb == IntPtr.Zero)
            {
                return null;
            }

            var table = *(IntPtr**)usb;
            try
            {
                byte* descriptor;
                if (((delegate* unmanaged<IntPtr, byte, byte**, int>)table[GetConfigurationDescriptorSlot])(usb, 0, &descriptor) != 0 || descriptor == null)
                {
                    return null;
                }

                var total = descriptor[2] | (descriptor[3] << 8);
                return total < 4 ? null : new ReadOnlySpan<byte>(descriptor, total).ToArray();
            }
            finally
            {
                ((delegate* unmanaged<IntPtr, uint>)table[ReleaseSlot])(usb);
            }
        }
        finally
        {
            CFRelease(type);
            CFRelease(plugInType);
        }
    }
}
