using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using UsbHelper.Core.Throughput;
using static UsbHelper.Detection.Windows.NativeMethods;

namespace UsbHelper.Detection.Windows;

/// <summary>
/// Reads the counters of disks and network adapters on USB devices (#585), with no administrator rights:
/// <list type="bullet">
/// <item>A disk: IOCTL_DISK_PERFORMANCE on a handle opened with no access rights and closed at once, so the drive can
/// still be ejected.</item>
/// <item>A network adapter: its interface statistics (bytes and packets received and sent), found by the adapter's
/// NetCfgInstanceId.</item>
/// </list>
/// Each is matched to its USB node by walking up the device tree (<see cref="ThroughputMatching"/>).
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsThroughputReader : IThroughputReader
{
    /// <inheritdoc/>
    public IReadOnlyList<ThroughputSource> Read(IReadOnlySet<string> nodeIds)
    {
        var sources = new List<ThroughputSource>();
        Disks(nodeIds, sources);
        Adapters(nodeIds, sources);
        return sources;
    }

    private static void Disks(IReadOnlySet<string> nodeIds, List<ThroughputSource> sources)
    {
        var guid = GuidDevInterfaceDisk;
        var set = SetupDiGetClassDevs(ref guid, null, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
        if (set == InvalidHandleValue)
        {
            return;
        }
        try
        {
            var deviceInterface = new SP_DEVICE_INTERFACE_DATA { cbSize = (uint)Marshal.SizeOf<SP_DEVICE_INTERFACE_DATA>() };
            for (uint i = 0; SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, i, ref deviceInterface); i++)
            {
                try
                {
                    var info = WindowsUsbReader.NewDevInfoData();
                    var path = WindowsUsbReader.InterfacePath(set, ref deviceInterface, ref info);
                    if (Owner(info.DevInst, nodeIds) is { } node && Counters(path) is { } counters)
                    {
                        sources.Add(new ThroughputSource(path, node, counters));
                    }
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    // A disk that went away or cannot be read is left out this time.
                }
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(set);
        }
    }

    // No access rights asked for: enough for IOCTL_DISK_PERFORMANCE, and it never holds the drive.
    private static ThroughputCounters? Counters(string path)
    {
        using var handle = CreateFile(path, 0, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            return null;
        }
        var buffer = new byte[DiskPerformance.Size];
        return DeviceIoControl(handle, IoctlDiskPerformance, [], 0, buffer, buffer.Length, out var returned, IntPtr.Zero)
            ? DiskPerformance.Parse(buffer, returned)
            : null;
    }

    private static void Adapters(IReadOnlySet<string> nodeIds, List<ThroughputSource> sources)
    {
        var owners = AdapterOwners(nodeIds);
        if (owners.Count == 0)
        {
            return;
        }
        NetworkInterface[] adapters;
        try
        {
            adapters = NetworkInterface.GetAllNetworkInterfaces();
        }
        catch (NetworkInformationException)
        {
            return; // No adapter list this time: none is reported, never a guess.
        }
        foreach (var adapter in adapters)
        {
            if (!owners.TryGetValue(adapter.Id, out var node))
            {
                continue;
            }
            try
            {
                var statistics = adapter.GetIPStatistics();
                sources.Add(new ThroughputSource(adapter.Id, node, new ThroughputCounters(
                    statistics.BytesReceived,
                    statistics.BytesSent,
                    statistics.UnicastPacketsReceived + statistics.NonUnicastPacketsReceived
                        + statistics.UnicastPacketsSent + statistics.NonUnicastPacketsSent)));
            }
            catch (NetworkInformationException)
            {
                // An adapter that went away is left out this time.
            }
        }
    }

    // The USB node of each present network adapter, by its NetCfgInstanceId ("{GUID}", the interface's Id).
    private static Dictionary<string, string> AdapterOwners(IReadOnlySet<string> nodeIds)
    {
        var owners = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var guid = GuidDevClassNet;
        var set = SetupDiGetClassDevs(ref guid, null, IntPtr.Zero, DIGCF_PRESENT);
        if (set == InvalidHandleValue)
        {
            return owners;
        }
        try
        {
            var info = WindowsUsbReader.NewDevInfoData();
            for (uint i = 0; SetupDiEnumDeviceInfo(set, i, ref info); i++)
            {
                if (Owner(info.DevInst, nodeIds) is not { } node)
                {
                    continue;
                }
                var key = SetupDiOpenDevRegKey(set, ref info, DICS_FLAG_GLOBAL, 0, DIREG_DRV, KEY_READ);
                if (key == InvalidHandleValue)
                {
                    continue;
                }
                using var driver = RegistryKey.FromHandle(new SafeRegistryHandle(key, ownsHandle: true));
                if (driver.GetValue("NetCfgInstanceId") is string id)
                {
                    owners[id] = node;
                }
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(set);
        }
        return owners;
    }

    private static string? Owner(uint devInst, IReadOnlySet<string> nodeIds) =>
        WindowsUsbReader.InstanceId(devInst) is { } start ? ThroughputMatching.OwnerOf(start, ParentOf, nodeIds) : null;

    private static string? ParentOf(string instanceId) =>
        CM_Locate_DevNode(out var devInst, instanceId, 0) == CR_SUCCESS && CM_Get_Parent(out var parent, devInst, 0) == CR_SUCCESS
            ? WindowsUsbReader.InstanceId(parent)
            : null;
}
