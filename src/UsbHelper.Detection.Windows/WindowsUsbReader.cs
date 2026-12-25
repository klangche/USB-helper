using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32.SafeHandles;
using UsbHelper.Core.Detection;
using static UsbHelper.Detection.Windows.NativeMethods;

namespace UsbHelper.Detection.Windows;

/// <summary>
/// Reads host controllers, hubs and ports through SetupAPI and the USB hub IOCTLs, the way USBView does.
/// Needs no administrator rights. Reads no speed or bandwidth information.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class WindowsUsbReader
{
    // Byte offsets in the packed (pshpack1) structures of usbioctl.h.
    private const int NodeInformationSize = 76; // USB_NODE_INFORMATION
    private const int NumberOfPortsOffset = 6; // NodeType (4), bDescriptorLength, bDescriptorType
    private const int ConnectionInformationSize = 512; // USB_NODE_CONNECTION_INFORMATION_EX with room for the pipe list
    private const int DeviceClassOffset = 8; // ConnectionIndex (4) + USB_DEVICE_DESCRIPTOR.bDeviceClass (4)
    private const int VendorIdOffset = 12; // ConnectionIndex (4) + USB_DEVICE_DESCRIPTOR.idVendor (8)
    private const int ProductIdOffset = 14;
    private const int SpeedOffset = 23; // USB_NODE_CONNECTION_INFORMATION_EX.Speed
    private const int DeviceIsHubOffset = 24;
    private const int ConnectionStatusOffset = 31;
    private const int RootHubNameOffset = 4; // USB_ROOT_HUB_NAME.ActualLength
    private const int ConnectionNameOffset = 8; // ConnectionIndex, ActualLength
    private const int NameBufferSize = 2048;
    private const int PortConnectorPropertiesSize = 512; // USB_PORT_CONNECTOR_PROPERTIES with room for the companion hub name
    private const int DeviceConnected = 1; // USB_CONNECTION_STATUS

    /// <param name="ByParent">#274: the device nodes below each device node, by the parent's instance id.</param>
    private sealed record DevNodeIndex(
        Dictionary<string, RawDevNode> ByDriverKey, Dictionary<string, RawDevNode> ByInstanceId, Dictionary<string, List<RawDevNode>> ByParent);

    public static IReadOnlyList<RawController> Read()
    {
        var devNodes = ReadUsbDevNodes();
        var controllers = new List<RawController>();
        var guid = GuidDevInterfaceUsbHostController;
        var set = SetupDiGetClassDevs(ref guid, null, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
        if (set == InvalidHandleValue)
        {
            throw new Win32Exception();
        }
        try
        {
            var deviceInterface = new SP_DEVICE_INTERFACE_DATA { cbSize = (uint)Marshal.SizeOf<SP_DEVICE_INTERFACE_DATA>() };
            for (uint i = 0; SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, i, ref deviceInterface); i++)
            {
                // A controller that cannot be read is reported, not allowed to hide the others.
                var info = NewDevInfoData();
                RawDevNode node;
                string path;
                try
                {
                    path = InterfacePath(set, ref deviceInterface, ref info);
                    node = DevNode(set, ref info);
                }
                catch (Win32Exception e)
                {
                    controllers.Add(new RawController(new RawDevNode($"controller{i}", "USB host controller", null), null, e.Message));
                    continue;
                }
                try
                {
                    using var handle = Open(path);
                    var rootHubName = ReadName(handle, IOCTL_USB_GET_ROOT_HUB_NAME, null, RootHubNameOffset);
                    controllers.Add(new RawController(node, ReadHub(rootHubName, devNodes), null));
                }
                catch (Win32Exception e)
                {
                    controllers.Add(new RawController(node, null, e.Message));
                }
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(set);
        }
        return WithUsb4Routers(controllers);
    }

    // The USB4 routers on each controller's link (#332), see Usb4RouterLinks. A system without Microsoft's USB4
    // connection manager lists no USB4 nodes, and its controllers stay "not measured".
    private static IReadOnlyList<RawController> WithUsb4Routers(List<RawController> controllers)
    {
        var hosts = Usb4RouterLinks.Depths(ReadUsb4Nodes());
        if (hosts.Count == 0)
        {
            return controllers;
        }
        var hostSlots = hosts.Select(host => (Usb4RouterLinks.Slot(LocationPaths(host.Key)), host.Value)).ToList();
        return [.. controllers.Select(controller =>
            Usb4RouterLinks.Link(hostSlots, Usb4RouterLinks.Slot(LocationPaths(controller.Node.InstanceId))) is ({ } routers, var link, var rate)
                ? controller with { Usb4Routers = routers, Usb4Link = link, Usb4Rate = rate }
                : controller)];
    }

    // Every present node of the USB4 enumerator, with its parent.
    private static List<Usb4Node> ReadUsb4Nodes()
    {
        var nodes = new List<Usb4Node>();
        var set = SetupDiGetClassDevs(IntPtr.Zero, "USB4", IntPtr.Zero, DIGCF_ALLCLASSES | DIGCF_PRESENT);
        if (set == InvalidHandleValue)
        {
            return nodes; // No USB4 enumerator on this system.
        }
        try
        {
            var info = NewDevInfoData();
            for (uint i = 0; SetupDiEnumDeviceInfo(set, i, ref info); i++)
            {
                try
                {
                    var node = DevNode(set, ref info);
                    var parent = CM_Get_Parent(out var up, info.DevInst, 0) == CR_SUCCESS ? InstanceId(up) : null;
                    nodes.Add(new Usb4Node(node.InstanceId, parent, node.Name,
                        NumberProperty(info.DevInst, Usb4LaneSpeed), NumberProperty(info.DevInst, Usb4LaneWidth)));
                }
                catch (Win32Exception)
                {
                    // A node that cannot be read is left out; its host router then counts what remains.
                }
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(set);
        }
        return nodes;
    }

    // A whole-number property of a device node (1, 2 or 4 bytes), or null when it is missing or of another type.
    private static uint? NumberProperty(uint devInst, in DEVPROPKEY key)
    {
        var buffer = new byte[8];
        var size = (uint)buffer.Length;
        return CM_Get_DevNode_Property(devInst, key, out var type, buffer, ref size, 0) == CR_SUCCESS
            ? Usb4RouterLinks.Number(type, buffer, size)
            : null;
    }

    // DEVPKEY_Device_LocationPaths of a device node, or none. A longer value than the buffer is read again at its size.
    private static IReadOnlyList<string> LocationPaths(string instanceId)
    {
        if (CM_Locate_DevNode(out var devInst, instanceId, 0) != CR_SUCCESS)
        {
            return [];
        }
        var size = (uint)NameBufferSize;
        var buffer = new byte[size];
        var result = CM_Get_DevNode_Property(devInst, DevpkeyDeviceLocationPaths, out var type, buffer, ref size, 0);
        if (result == CR_BUFFER_SMALL)
        {
            buffer = new byte[size];
            result = CM_Get_DevNode_Property(devInst, DevpkeyDeviceLocationPaths, out type, buffer, ref size, 0);
        }
        return result == CR_SUCCESS && type == DevpropTypeStringList ? CompatibleIds.Parse(buffer, size) : [];
    }

    /// <summary>Reads one hub and everything below it again.</summary>
    public static RawHub ReadHub(string hubInstanceId)
    {
        var devNodes = ReadUsbDevNodes();
        devNodes.ByInstanceId.TryGetValue(hubInstanceId, out var node);
        var guid = GuidDevInterfaceUsbHub;
        var set = SetupDiGetClassDevs(ref guid, hubInstanceId, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
        if (set == InvalidHandleValue)
        {
            return new RawHub(node, [], new Win32Exception().Message);
        }
        try
        {
            var deviceInterface = new SP_DEVICE_INTERFACE_DATA { cbSize = (uint)Marshal.SizeOf<SP_DEVICE_INTERFACE_DATA>() };
            if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, 0, ref deviceInterface))
            {
                return new RawHub(node, [], "The hub is no longer present.");
            }
            var info = NewDevInfoData();
            return ReadHub(InterfacePath(set, ref deviceInterface, ref info), node, devNodes);
        }
        catch (Win32Exception e)
        {
            return new RawHub(node, [], e.Message);
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(set);
        }
    }

    /// <summary>The parent device node's instance id, or null when the device is gone.</summary>
    public static string? ParentInstanceId(string instanceId)
    {
        if (CM_Locate_DevNode(out var devInst, instanceId, 0) != CR_SUCCESS || CM_Get_Parent(out var parent, devInst, 0) != CR_SUCCESS)
        {
            return null;
        }
        return InstanceId(parent);
    }

    internal static string? InstanceId(uint devInst)
    {
        var buffer = new byte[NameBufferSize];
        return CM_Get_Device_ID(devInst, buffer, NameBufferSize / 2, 0) == CR_SUCCESS ? Decode(buffer, 0).ToUpperInvariant() : null;
    }

    private static RawHub ReadHub(string symbolicName, DevNodeIndex devNodes) =>
        ReadHub(
            HubName.ToDevicePath(symbolicName),
            devNodes.ByInstanceId.GetValueOrDefault(HubName.ToInstanceId(symbolicName)),
            devNodes);

    private static RawHub ReadHub(string devicePath, RawDevNode? node, DevNodeIndex devNodes)
    {
        try
        {
            using var handle = Open(devicePath);
            var information = new byte[NodeInformationSize];
            Ioctl(handle, IOCTL_USB_GET_NODE_INFORMATION, information, information.Length);
            var ports = new List<RawPort>();
            for (var port = 1; port <= information[NumberOfPortsOffset]; port++)
            {
                ports.Add(ReadPort(handle, port, devNodes));
            }
            return new RawHub(node, ports, null);
        }
        catch (Win32Exception e)
        {
            return new RawHub(node, [], e.Message);
        }
    }

    private static RawPort ReadPort(SafeFileHandle hub, int port, DevNodeIndex devNodes)
    {
        var information = new byte[ConnectionInformationSize];
        BitConverter.TryWriteBytes(information, (uint)port);
        try
        {
            Ioctl(hub, IOCTL_USB_GET_NODE_CONNECTION_INFORMATION_EX, information, information.Length);
        }
        catch (Win32Exception e)
        {
            return new RawPort(port, 0, false, 0, 0, null, null) { Error = e.Message };
        }
        var status = BitConverter.ToInt32(information, ConnectionStatusOffset);
        var isHub = information[DeviceIsHubOffset] != 0;

        RawDevNode? device = null;
        RawHub? childHub = null;
        IReadOnlyList<int>? interfaceClasses = null;
        AudioDirections? audio = null;
        if (status != 0)
        {
            if (TryReadName(hub, IOCTL_USB_GET_NODE_CONNECTION_DRIVERKEY_NAME, port) is { } driverKey)
            {
                devNodes.ByDriverKey.TryGetValue(driverKey, out device);
            }
            // #274: from the compatible ids first; the configuration descriptor only when they say nothing. Only a device
            // that finished enumeration has one (USB_CONNECTION_STATUS DeviceConnected).
            if (status == DeviceConnected && !isHub)
            {
                IReadOnlyList<RawDevNode> interfaces = device != null && devNodes.ByParent.TryGetValue(device.InstanceId, out var children) ? children : [];
                (byte[] Buffer, int Returned)? reply = null;
                (byte[] Buffer, int Returned)? Configuration() => reply ??= ReadConfiguration(hub, port);
                interfaceClasses = CompatibleIds.InterfaceClasses(
                    information[DeviceClassOffset], device, interfaces,
                    () => Configuration() is var (bytes, length) ? ConfigurationDescriptor.InterfaceClasses(bytes, length) : null);
                // Only the descriptor says which way an audio device's sound goes, so an audio device is asked for it.
                if (interfaceClasses?.Contains(UsbDeviceKinds.AudioClass) == true && Configuration() is var (buffer, returned))
                {
                    audio = ConfigurationDescriptor.AudioDirections(buffer, returned);
                }
            }
            if (isHub && TryReadName(hub, IOCTL_USB_GET_NODE_CONNECTION_NAME, port) is { } hubName)
            {
                childHub = ReadHub(hubName, devNodes);
            }
        }
        var (userConnectable, usbC, companion) = ReadConnector(hub, port);
        var protocols = PortProtocols.Request(port);
        var protocolsRead = DeviceIoControl(hub, IOCTL_USB_GET_NODE_CONNECTION_INFORMATION_EX_V2, protocols, protocols.Length, protocols, protocols.Length,
            out var protocolsLength, IntPtr.Zero);
        return new RawPort(
            port,
            status,
            isHub,
            BitConverter.ToUInt16(information, VendorIdOffset),
            BitConverter.ToUInt16(information, ProductIdOffset),
            device,
            childHub)
        {
            UserConnectable = userConnectable,
            UsbC = usbC,
            // Null when Windows does not say, for example before Windows 8 or when the hub driver does not answer (#193).
            Bus = protocolsRead ? PortProtocols.Bus(protocols, protocolsLength) : null,
            LinkSpeed = status == DeviceConnected
                ? PortProtocols.LinkSpeed(information[SpeedOffset], protocolsRead ? protocols : null, protocolsRead ? protocolsLength : 0)
                : null,
            CompanionPortNumber = companion?.Port,
            CompanionHubName = companion?.HubName,
            InterfaceClasses = interfaceClasses,
            Audio = audio,
        };
    }

    // #274: the device's configuration descriptor, read in two steps as USBView does: the first 9 bytes for the total
    // length, then all of it. Null when Windows does not return it. This sends two requests to the device, so it is only
    // for a device whose compatible ids say nothing, and for an audio device's directions.
    private static (byte[] Buffer, int Returned)? ReadConfiguration(SafeFileHandle hub, int port)
    {
        var head = ConfigurationDescriptor.Request(port, ConfigurationDescriptor.HeaderLength);
        if (!DeviceIoControl(hub, IOCTL_USB_GET_DESCRIPTOR_FROM_NODE_CONNECTION, head, head.Length, head, head.Length, out var returned, IntPtr.Zero)
            || ConfigurationDescriptor.TotalLength(head, returned) is not { } total)
        {
            return null;
        }
        var all = ConfigurationDescriptor.Request(port, total);
        return DeviceIoControl(hub, IOCTL_USB_GET_DESCRIPTOR_FROM_NODE_CONNECTION, all, all.Length, all, all.Length, out returned, IntPtr.Zero)
            ? (all, returned)
            : null;
    }

    // Nulls when Windows does not say, for example before Windows 8 or when the hub driver does not answer.
    private static (bool? UserConnectable, bool? UsbC, (int Port, string HubName)? Companion) ReadConnector(SafeFileHandle hub, int port)
    {
        var buffer = new byte[PortConnectorPropertiesSize];
        BitConverter.TryWriteBytes(buffer, (uint)port);
        return DeviceIoControl(hub, IOCTL_USB_GET_PORT_CONNECTOR_PROPERTIES, buffer, buffer.Length, buffer, buffer.Length, out var returned, IntPtr.Zero)
            ? (PortConnector.IsUserConnectable(buffer, returned), PortConnector.IsTypeC(buffer, returned), PortConnector.Companion(buffer, returned))
            : (null, null, null);
    }

    // All present devices enumerated by the USB bus driver: hubs and the devices on their ports.
    private static DevNodeIndex ReadUsbDevNodes()
    {
        var index = new DevNodeIndex(new(StringComparer.OrdinalIgnoreCase), new(StringComparer.OrdinalIgnoreCase), new(StringComparer.OrdinalIgnoreCase));
        var set = SetupDiGetClassDevs(IntPtr.Zero, "USB", IntPtr.Zero, DIGCF_ALLCLASSES | DIGCF_PRESENT);
        if (set == InvalidHandleValue)
        {
            throw new Win32Exception();
        }
        try
        {
            var info = NewDevInfoData();
            for (uint i = 0; SetupDiEnumDeviceInfo(set, i, ref info); i++)
            {
                RawDevNode node;
                try
                {
                    node = DevNode(set, ref info);
                }
                catch (Win32Exception)
                {
                    continue; // Its port then shows an unknown device instead of failing the whole read.
                }
                index.ByInstanceId[node.InstanceId] = node;
                if (StringProperty(set, ref info, SPDRP_DRIVER) is { } driverKey)
                {
                    index.ByDriverKey[driverKey] = node;
                }
                if (CM_Get_Parent(out var parent, info.DevInst, 0) == CR_SUCCESS && InstanceId(parent) is { } parentId)
                {
                    if (!index.ByParent.TryGetValue(parentId, out var children))
                    {
                        index.ByParent[parentId] = children = [];
                    }
                    children.Add(node);
                }
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(set);
        }
        return index;
    }

    private static RawDevNode DevNode(IntPtr set, ref SP_DEVINFO_DATA info)
    {
        var buffer = new byte[NameBufferSize];
        if (!SetupDiGetDeviceInstanceId(set, ref info, buffer, NameBufferSize / 2, out _))
        {
            throw new Win32Exception();
        }
        var instanceId = Decode(buffer, 0).ToUpperInvariant(); // Instance ids are case-insensitive; keep one form.
        var busReported = BusReportedName(set, ref info);
        var name = DeviceName.Choose(busReported,
            StringProperty(set, ref info, SPDRP_FRIENDLYNAME), StringProperty(set, ref info, SPDRP_DEVICEDESC), instanceId);
        int? problem = CM_Get_DevNode_Status(out var status, out var problemNumber, info.DevInst, 0) == CR_SUCCESS
            && (status & DN_HAS_PROBLEM) != 0 ? (int)problemNumber : null;
        var container = new byte[16];
        var containerId = SetupDiGetDeviceProperty(set, ref info, DevpkeyDeviceContainerId, out var containerType, container, 16, out var size, 0)
            ? ContainerIds.FromProperty(containerType, container, size)
            : null;
        var ids = new byte[NameBufferSize];
        var compatibleIds = SetupDiGetDeviceRegistryProperty(set, ref info, SPDRP_COMPATIBLEIDS, out _, ids, NameBufferSize, out var idsSize)
            ? CompatibleIds.Parse(ids, idsSize)
            : [];
        // The ACPI _PLD of the device's connector (#342); a few dozen bytes, binary.
        var location = new byte[256];
        var physicalLocation = SetupDiGetDeviceProperty(set, ref info, DevpkeyDevicePhysicalDeviceLocation, out var locationType, location, (uint)location.Length, out var locationSize, 0)
            && locationType == DevpropTypeBinary && locationSize > 0
                ? Convert.ToHexString(location, 0, (int)locationSize)
                : null;
        var local = new byte[1];
        bool? inLocalMachine = SetupDiGetDeviceProperty(set, ref info, DevpkeyDeviceInLocalMachineContainer, out var localType, local, 1, out var localSize, 0)
            && localType == DevpropTypeBoolean && localSize == 1
                ? local[0] != 0
                : null;
        return new RawDevNode(instanceId, name, problem)
        {
            NoBusReportedName = string.IsNullOrWhiteSpace(busReported),
            ContainerId = containerId,
            CompatibleIds = compatibleIds,
            PhysicalLocation = physicalLocation,
            InLocalMachine = inLocalMachine,
        };
    }

    private static string? StringProperty(IntPtr set, ref SP_DEVINFO_DATA info, uint property)
    {
        var buffer = new byte[NameBufferSize];
        return SetupDiGetDeviceRegistryProperty(set, ref info, property, out _, buffer, NameBufferSize, out _)
            ? Decode(buffer, 0)
            : null;
    }

    private static string? BusReportedName(IntPtr set, ref SP_DEVINFO_DATA info)
    {
        var buffer = new byte[NameBufferSize];
        return SetupDiGetDeviceProperty(set, ref info, DevpkeyDeviceBusReportedDeviceDesc, out var type, buffer, NameBufferSize, out _, 0)
            && type == DEVPROP_TYPE_STRING
            ? Decode(buffer, 0)
            : null;
    }

    internal static string InterfacePath(IntPtr set, ref SP_DEVICE_INTERFACE_DATA deviceInterface, ref SP_DEVINFO_DATA info)
    {
        // The first call only reports the size needed.
        SetupDiGetDeviceInterfaceDetail(set, ref deviceInterface, IntPtr.Zero, 0, out var size, ref info);
        if (size == 0)
        {
            throw new Win32Exception();
        }
        var detail = Marshal.AllocHGlobal((int)size);
        try
        {
            // cbSize of SP_DEVICE_INTERFACE_DETAIL_DATA_W: 8 on 64-bit, 6 on 32-bit.
            Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);
            if (!SetupDiGetDeviceInterfaceDetail(set, ref deviceInterface, detail, size, out _, ref info))
            {
                throw new Win32Exception();
            }
            return Marshal.PtrToStringUni(detail + 4)!;
        }
        finally
        {
            Marshal.FreeHGlobal(detail);
        }
    }

    private static SafeFileHandle Open(string path)
    {
        var handle = CreateFile(path, GENERIC_WRITE, FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            var error = new Win32Exception();
            handle.Dispose();
            throw error;
        }
        return handle;
    }

    private static string? TryReadName(SafeFileHandle hub, uint ioControlCode, int port)
    {
        try
        {
            return ReadName(hub, ioControlCode, port, ConnectionNameOffset);
        }
        catch (Win32Exception)
        {
            return null;
        }
    }

    private static string ReadName(SafeFileHandle device, uint ioControlCode, int? port, int nameOffset)
    {
        var buffer = new byte[NameBufferSize];
        var inputSize = 0;
        if (port is int index)
        {
            BitConverter.TryWriteBytes(buffer, (uint)index);
            inputSize = buffer.Length;
        }
        Ioctl(device, ioControlCode, buffer, inputSize);
        return Decode(buffer, nameOffset);
    }

    private static void Ioctl(SafeFileHandle device, uint ioControlCode, byte[] buffer, int inputSize)
    {
        if (!DeviceIoControl(device, ioControlCode, buffer, inputSize, buffer, buffer.Length, out _, IntPtr.Zero))
        {
            throw new Win32Exception();
        }
    }

    internal static SP_DEVINFO_DATA NewDevInfoData() => new() { cbSize = (uint)Marshal.SizeOf<SP_DEVINFO_DATA>() };

    // UTF-16 text up to the first NUL.
    private static string Decode(byte[] buffer, int offset)
    {
        var text = Encoding.Unicode.GetString(buffer, offset, buffer.Length - offset);
        var end = text.IndexOf('\0');
        return end < 0 ? text : text[..end];
    }
}
