using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace UsbHelper.Detection.MacOS;

/// <summary>
/// Reads and sets the system volume of an output device by its name, through Core Audio (the same volume as the Sound
/// settings). A device with no volume control (some USB DACs have none; their volume is on the device) gives null or false:
/// the caller then says honestly that it cannot be set.
/// </summary>
[SupportedOSPlatform("macos")]
public static partial class MacVolume
{
    private const string CoreAudio = "/System/Library/Frameworks/CoreAudio.framework/CoreAudio";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const uint SystemObject = 1;
    private const uint Utf8 = 0x08000100;

    [StructLayout(LayoutKind.Sequential)]
    private struct Address
    {
        public uint Selector;
        public uint Scope;
        public uint Element;
    }

    private static uint Code(string four) => ((uint)four[0] << 24) | ((uint)four[1] << 16) | ((uint)four[2] << 8) | four[3];

    private static Address At(string selector, string scope, uint element = 0) => new() { Selector = Code(selector), Scope = Code(scope), Element = element };

    /// <summary>The volume of the output device called <paramref name="name"/>, 0 to 1; null when it cannot be read.</summary>
    public static double? Get(string name)
    {
        try
        {
            if (Find(name) is not { } device)
            {
                return null;
            }
            var main = At("vmvc", "outp");
            if (ReadFloat(device, ref main) is { } level)
            {
                return level;
            }
            var element0 = At("volm", "outp");
            if (ReadFloat(device, ref element0) is { } whole)
            {
                return whole;
            }
            var left = At("volm", "outp", 1);
            return ReadFloat(device, ref left);
        }
        catch (Exception e) when (e is EntryPointNotFoundException or DllNotFoundException)
        {
            return null;
        }
    }

    /// <summary>Sets the volume of the output device called <paramref name="name"/> to <paramref name="level"/> (0 to 1); false when it cannot be set.</summary>
    public static bool Set(string name, double level)
    {
        try
        {
            if (Find(name) is not { } device)
            {
                return false;
            }
            var value = (float)Math.Clamp(level, 0, 1);
            var main = At("vmvc", "outp");
            if (WriteFloat(device, ref main, value))
            {
                return true;
            }
            // No main volume: the main element of the plain volume, then the left and right channel volumes together.
            var element0 = At("volm", "outp");
            if (WriteFloat(device, ref element0, value))
            {
                return true;
            }
            var left = At("volm", "outp", 1);
            var right = At("volm", "outp", 2);
            var one = WriteFloat(device, ref left, value);
            var two = WriteFloat(device, ref right, value);
            return one || two;
        }
        catch (Exception e) when (e is EntryPointNotFoundException or DllNotFoundException)
        {
            return false;
        }
    }

    private static uint? Find(string name)
    {
        var devices = At("dev#", "glob");
        if (AudioObjectGetPropertyDataSize(SystemObject, ref devices, 0, IntPtr.Zero, out var size) != 0 || size == 0)
        {
            return null;
        }
        var list = Marshal.AllocHGlobal((int)size);
        try
        {
            if (AudioObjectGetPropertyData(SystemObject, ref devices, 0, IntPtr.Zero, ref size, list) != 0)
            {
                return null;
            }
            uint? close = null;
            for (var index = 0; index < size / 4; index++)
            {
                var device = (uint)Marshal.ReadInt32(list, index * 4);
                var found = NameOf(device);
                if (found == name)
                {
                    return device;
                }
                // The audio library may shorten or extend a name a little; the first device whose name contains it will do.
                if (close == null && found != null && (found.Contains(name, StringComparison.OrdinalIgnoreCase) || name.Contains(found, StringComparison.OrdinalIgnoreCase)))
                {
                    close = device;
                }
            }
            return close;
        }
        finally
        {
            Marshal.FreeHGlobal(list);
        }
    }

    private static string? NameOf(uint device)
    {
        var address = At("lnam", "glob");
        var size = (uint)IntPtr.Size;
        var holder = Marshal.AllocHGlobal(IntPtr.Size);
        try
        {
            if (AudioObjectGetPropertyData(device, ref address, 0, IntPtr.Zero, ref size, holder) != 0)
            {
                return null;
            }
            var text = Marshal.ReadIntPtr(holder);
            if (text == IntPtr.Zero)
            {
                return null;
            }
            try
            {
                var buffer = new byte[512];
                return CFStringGetCString(text, buffer, buffer.Length, Utf8) ? Encoding.UTF8.GetString(buffer, 0, Array.IndexOf(buffer, (byte)0)) : null;
            }
            finally
            {
                CFRelease(text);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(holder);
        }
    }

    private static float? ReadFloat(uint device, ref Address address)
    {
        if (AudioObjectHasProperty(device, ref address) == 0)
        {
            return null;
        }
        var size = 4u;
        var holder = Marshal.AllocHGlobal(4);
        try
        {
            return AudioObjectGetPropertyData(device, ref address, 0, IntPtr.Zero, ref size, holder) == 0 ? BitConverter.Int32BitsToSingle(Marshal.ReadInt32(holder)) : null;
        }
        finally
        {
            Marshal.FreeHGlobal(holder);
        }
    }

    private static bool WriteFloat(uint device, ref Address address, float value)
    {
        if (AudioObjectHasProperty(device, ref address) == 0 || AudioObjectIsPropertySettable(device, ref address, out var settable) != 0 || settable == 0)
        {
            return false;
        }
        var holder = Marshal.AllocHGlobal(4);
        try
        {
            Marshal.WriteInt32(holder, BitConverter.SingleToInt32Bits(value));
            return AudioObjectSetPropertyData(device, ref address, 0, IntPtr.Zero, 4, holder) == 0;
        }
        finally
        {
            Marshal.FreeHGlobal(holder);
        }
    }

    [LibraryImport(CoreAudio)]
    private static partial int AudioObjectGetPropertyDataSize(uint objectId, ref Address address, uint qualifierSize, IntPtr qualifier, out uint size);

    [LibraryImport(CoreAudio)]
    private static partial int AudioObjectGetPropertyData(uint objectId, ref Address address, uint qualifierSize, IntPtr qualifier, ref uint size, IntPtr data);

    [LibraryImport(CoreAudio)]
    private static partial int AudioObjectSetPropertyData(uint objectId, ref Address address, uint qualifierSize, IntPtr qualifier, uint size, IntPtr data);

    [LibraryImport(CoreAudio)]
    private static partial byte AudioObjectHasProperty(uint objectId, ref Address address);

    [LibraryImport(CoreAudio)]
    private static partial int AudioObjectIsPropertySettable(uint objectId, ref Address address, out byte settable);

    [LibraryImport(CoreFoundation)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool CFStringGetCString(IntPtr text, byte[] buffer, nint size, uint encoding);

    [LibraryImport(CoreFoundation)]
    private static partial void CFRelease(IntPtr thing);
}
