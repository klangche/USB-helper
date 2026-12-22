using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace UsbHelper.Detection.Windows;

/// <summary>
/// Reads the system volume and mute state of a playback device by its friendly name, through the Core Audio endpoint volume
/// (the same as the Windows sound settings). It never changes them. A device without a volume control, or a name no device
/// has, gives null: the caller then says to set the volume on the device.
/// </summary>
[SupportedOSPlatform("windows")]
public static class WindowsVolume
{
    /// <summary>The volume (0 to 1) and mute state of the playback device called <paramref name="name"/>; null when they cannot be read.</summary>
    public static (double Level, bool Muted)? Get(string name)
    {
        try
        {
            return WithVolume<(double, bool)>(name, volume =>
                volume.GetMasterVolumeLevelScalar(out var level) == 0 ? (level, volume.GetMute(out var muted) == 0 && muted) : null);
        }
        catch (Exception e) when (e is COMException or InvalidCastException or InvalidOperationException)
        {
            return null;
        }
    }

    private static T? WithVolume<T>(string name, Func<IAudioEndpointVolume, T?> use)
        where T : struct
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        const int Render = 0;
        const int Active = 1;
        if (enumerator.EnumAudioEndpoints(Render, Active, out var devices) != 0)
        {
            return null;
        }
        devices.GetCount(out var count);
        for (uint index = 0; index < count; index++)
        {
            devices.Item(index, out var device);
            if (!string.Equals(FriendlyName(device), name, StringComparison.Ordinal))
            {
                continue;
            }
            var id = typeof(IAudioEndpointVolume).GUID;
            if (device.Activate(ref id, 23, IntPtr.Zero, out var endpoint) != 0)
            {
                return null;
            }
            return use((IAudioEndpointVolume)endpoint);
        }
        return null;
    }

    private static string? FriendlyName(IMMDevice device)
    {
        if (device.OpenPropertyStore(0, out var store) != 0)
        {
            return null;
        }
        var key = new PropertyKey { Format = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), Id = 14 };
        if (store.GetValue(ref key, out var value) != 0)
        {
            return null;
        }
        try
        {
            // VT_LPWSTR (31): the text pointer follows the 8-byte header.
            return value.Type == 31 ? Marshal.PtrToStringUni(value.Pointer) : null;
        }
        finally
        {
            PropVariantClear(ref value);
        }
    }

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PropVariant value);

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey
    {
        public Guid Format;
        public int Id;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropVariant
    {
        public ushort Type;
        public ushort Reserved1;
        public ushort Reserved2;
        public ushort Reserved3;
        public IntPtr Pointer;
        public IntPtr Extra;
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumerator
    {
    }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig]
        int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        [PreserveSig]
        int GetCount(out uint count);

        [PreserveSig]
        int Item(uint index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig]
        int Activate(ref Guid id, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object endpoint);

        [PreserveSig]
        int OpenPropertyStore(int access, out IPropertyStore store);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig]
        int GetCount(out uint count);

        [PreserveSig]
        int GetAt(uint index, out PropertyKey key);

        [PreserveSig]
        int GetValue(ref PropertyKey key, out PropVariant value);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        [PreserveSig]
        int RegisterControlChangeNotify(IntPtr notify);

        [PreserveSig]
        int UnregisterControlChangeNotify(IntPtr notify);

        [PreserveSig]
        int GetChannelCount(out uint count);

        [PreserveSig]
        int SetMasterVolumeLevel(float level, ref Guid context);

        [PreserveSig]
        int SetMasterVolumeLevelScalar(float level, ref Guid context);

        [PreserveSig]
        int GetMasterVolumeLevel(out float level);

        [PreserveSig]
        int GetMasterVolumeLevelScalar(out float level);

        // The next five only hold their places in the interface's order, up to GetMute.
        [PreserveSig]
        int SetChannelVolumeLevel(uint channel, float level, ref Guid context);

        [PreserveSig]
        int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid context);

        [PreserveSig]
        int GetChannelVolumeLevel(uint channel, out float level);

        [PreserveSig]
        int GetChannelVolumeLevelScalar(uint channel, out float level);

        [PreserveSig]
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool muted, ref Guid context);

        [PreserveSig]
        int GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
    }
}
