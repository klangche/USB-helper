using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace UsbHelper.Detection.Linux;

/// <summary>One open video node, as far as the camera list and test need it; a fake one stands in for it in tests.</summary>
internal interface IV4l2Device : IDisposable
{
    /// <summary>Runs the request on <paramref name="data"/>; 0, or the system's error number.</summary>
    int Ioctl(uint request, byte[] data);

    /// <summary>Waits until a frame is ready, at most <paramref name="milliseconds"/>.</summary>
    bool Wait(int milliseconds);

    /// <summary>Maps one of the driver's frame buffers; zero when it cannot.</summary>
    nint Map(int length, uint offset);

    void Copy(nint buffer, byte[] to, int length);

    void Unmap(nint buffer, int length);
}

/// <summary>
/// The parts of Video4Linux2 used here. The structures are byte arrays with the offsets of <c>linux/videodev2.h</c> on
/// 64-bit Linux (x64 and arm64, the two the app is built for).
/// </summary>
internal static class V4l2
{
    public const uint QueryCap = 0x80685600, EnumFmt = 0xC0405602, EnumFrameSizes = 0xC02C564A, EnumFrameIntervals = 0xC034564B;
    public const uint GetFormat = 0xC0D05604, SetFormat = 0xC0D05605, RequestBuffers = 0xC0145608, QueryBuffer = 0xC0585609;
    public const uint Queue = 0xC058560F, Dequeue = 0xC0585611, StreamOn = 0x40045612, StreamOff = 0x40045613;
    public const uint GetParm = 0xC0CC5615, SetParm = 0xC0CC5616;

    public const int PermissionDenied = 13, Busy = 16, NoDevice = 19;

    public const uint CaptureCapability = 0x1, StreamingCapability = 0x04000000, DeviceCapsGiven = 0x80000000;

    public static uint U32(byte[] data, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset));

    public static void Put(byte[] data, int offset, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset), value);

    /// <summary>A new structure of <paramref name="size"/> bytes with the given 32-bit fields set.</summary>
    public static byte[] Data(int size, params (int Offset, uint Value)[] fields)
    {
        var data = new byte[size];
        foreach (var (offset, value) in fields)
        {
            Put(data, offset, value);
        }
        return data;
    }

    public static string FourCc(uint code) =>
        new string([(char)(code & 0xFF), (char)(code >> 8 & 0xFF), (char)(code >> 16 & 0xFF), (char)(code >> 24 & 0x7F)]).Trim('\0', ' ');

    /// <summary>Opens the node; null with the error number when it cannot.</summary>
    public static IV4l2Device? Open(string path, out int error)
    {
        const int readWrite = 2, nonBlocking = 0x800;
        var handle = open(path, readWrite | nonBlocking);
        error = handle < 0 ? Marshal.GetLastWin32Error() : 0;
        return handle < 0 ? null : new Node(handle);
    }

    private sealed class Node(int handle) : IV4l2Device
    {
        public int Ioctl(uint request, byte[] data)
        {
            const int interrupted = 4;
            int error;
            do
            {
                if (ioctl(handle, request, data) >= 0)
                {
                    return 0;
                }
                error = Marshal.GetLastWin32Error();
            }
            while (error == interrupted);
            return error;
        }

        public bool Wait(int milliseconds)
        {
            var wanted = new PollHandle { Handle = handle, Events = 1 };
            return poll(ref wanted, 1, milliseconds) > 0;
        }

        public nint Map(int length, uint offset)
        {
            const int readWrite = 3, shared = 1;
            var at = mmap(0, length, readWrite, shared, handle, (nint)offset);
            return at == -1 ? 0 : at;
        }

        public void Copy(nint buffer, byte[] to, int length) => Marshal.Copy(buffer, to, 0, length);

        public void Unmap(nint buffer, int length) => _ = munmap(buffer, length);

        public void Dispose() => _ = close(handle);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PollHandle
    {
        public int Handle;
        public short Events;
        public short Returned;
    }

    [DllImport("libc", SetLastError = true)]
    private static extern int open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);

    [DllImport("libc", SetLastError = true)]
    private static extern int close(int handle);

    [DllImport("libc", SetLastError = true)]
    private static extern int ioctl(int handle, nuint request, byte[] data);

    [DllImport("libc", SetLastError = true)]
    private static extern int poll(ref PollHandle handles, nuint count, int timeout);

    [DllImport("libc", SetLastError = true)]
    private static extern nint mmap(nint address, nint length, int protection, int flags, int handle, nint offset);

    [DllImport("libc", SetLastError = true)]
    private static extern int munmap(nint address, nint length);
}
