using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace UsbHelper.Detection.Windows;

/// <summary>SetupAPI, cfgmgr32 and kernel32 functions and constants used for USB enumeration.</summary>
[SupportedOSPlatform("windows")]
internal static class NativeMethods
{
    public static readonly Guid GuidDevInterfaceUsbHostController = new("3abf6f2d-71c4-462a-8a92-1e6861e6af27");
    public static readonly Guid GuidDevInterfaceUsbHub = new("f18a0e88-c30c-11d0-8815-00a0c906bed8");

    public const uint DIGCF_PRESENT = 0x2;
    public const uint DIGCF_ALLCLASSES = 0x4;
    public const uint DIGCF_DEVICEINTERFACE = 0x10;

    public const uint SPDRP_DEVICEDESC = 0x0;
    public const uint SPDRP_COMPATIBLEIDS = 0x2;
    public const uint SPDRP_DRIVER = 0x9;
    public const uint SPDRP_FRIENDLYNAME = 0xC;

    // DEVPKEY_Device_BusReportedDeviceDesc from devpkey.h: the product string the device reports.
    public static readonly DEVPROPKEY DevpkeyDeviceBusReportedDeviceDesc = new(new Guid("540b947e-8b40-45bc-a8a2-6a0b894cbda2"), 4);
    public const uint DEVPROP_TYPE_STRING = 0x12;

    // DEVPKEY_Device_ContainerId from devpkey.h: the physical device a device node belongs to (#143).
    public static readonly DEVPROPKEY DevpkeyDeviceContainerId = new(new Guid("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c"), 2);

    // DEVPKEY_Device_PhysicalDeviceLocation from devpkey.h: the ACPI _PLD buffer of the device's connector (#342).
    public static readonly DEVPROPKEY DevpkeyDevicePhysicalDeviceLocation = new(new Guid("540b947e-8b40-45bc-a8a2-6a0b894cbda2"), 9);

    // DEVPROP_TYPE_BINARY from devpropdef.h: the type of DEVPKEY_Device_PhysicalDeviceLocation.
    public const uint DevpropTypeBinary = 0x1003;

    // DEVPKEY_Device_InLocalMachineContainer from devpkey.h (#330), a DEVPROP_TYPE_BOOLEAN: 0xFF true, 0 false.
    public static readonly DEVPROPKEY DevpkeyDeviceInLocalMachineContainer = new(new Guid("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c"), 4);

    public const uint DevpropTypeBoolean = 0x11;

    // DEVPKEY_Device_LocationPaths from devpkey.h (#332), a DEVPROP_TYPE_STRING_LIST: not localized, unlike LocationInfo.
    public static readonly DEVPROPKEY DevpkeyDeviceLocationPaths = new(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 37);

    public const uint DevpropTypeStringList = 0x2012;

    // A USB4 device router's link (#576, #578): undocumented, readable without administrator rights.
    public static readonly DEVPROPKEY Usb4LaneSpeed = new(new Guid("5df7e321-1c1b-4ce2-b4fa-55f4a5bc2cb6"), 20);
    public static readonly DEVPROPKEY Usb4LaneWidth = new(new Guid("5df7e321-1c1b-4ce2-b4fa-55f4a5bc2cb6"), 21);

    // CR_BUFFER_SMALL from cfgmgr32.h: the property is larger than the buffer; the call returns the size it needs.
    public const uint CR_BUFFER_SMALL = 0x1A;

    public const uint DN_HAS_PROBLEM = 0x400;
    public const uint CR_SUCCESS = 0;

    // CM_NOTIFY_FILTER: cbSize, Flags, FilterType, Reserved, then a union whose largest member is
    // WCHAR InstanceId[MAX_DEVICE_ID_LEN = 200].
    public const int CM_NOTIFY_FILTER_SIZE = 16 + 400;
    public const uint CM_NOTIFY_FILTER_FLAG_ALL_DEVICE_INSTANCES = 0x2;
    public const uint CM_NOTIFY_FILTER_TYPE_DEVICEINSTANCE = 2;
    public const uint CM_NOTIFY_ACTION_DEVICEINSTANCEENUMERATED = 7;
    public const uint CM_NOTIFY_ACTION_DEVICEINSTANCESTARTED = 8;
    public const uint CM_NOTIFY_ACTION_DEVICEINSTANCEREMOVED = 9;

    // CM_NOTIFY_EVENT_DATA: FilterType, Reserved, then the instance id.
    public const int CM_NOTIFY_EVENT_DATA_INSTANCE_ID_OFFSET = 8;

    public const uint GENERIC_WRITE = 0x40000000;
    public const uint FILE_SHARE_WRITE = 0x2;
    public const uint OPEN_EXISTING = 3;

    // CTL_CODE(FILE_DEVICE_USB, function, METHOD_BUFFERED, FILE_ANY_ACCESS) from usbioctl.h.
    public const uint IOCTL_USB_GET_ROOT_HUB_NAME = 0x220408;
    public const uint IOCTL_USB_GET_NODE_INFORMATION = 0x220408;
    public const uint IOCTL_USB_GET_DESCRIPTOR_FROM_NODE_CONNECTION = 0x220410;
    public const uint IOCTL_USB_GET_NODE_CONNECTION_NAME = 0x220414;
    public const uint IOCTL_USB_GET_NODE_CONNECTION_DRIVERKEY_NAME = 0x220420;
    public const uint IOCTL_USB_GET_NODE_CONNECTION_INFORMATION_EX = 0x220448;
    public const uint IOCTL_USB_GET_PORT_CONNECTOR_PROPERTIES = 0x220478; // Windows 8 and later
    public const uint IOCTL_USB_GET_NODE_CONNECTION_INFORMATION_EX_V2 = 0x22045C; // Windows 8 and later

    public static readonly IntPtr InvalidHandleValue = new(-1);

    [StructLayout(LayoutKind.Sequential)]
    public struct SP_DEVINFO_DATA
    {
        public uint cbSize;
        public Guid ClassGuid;
        public uint DevInst;
        public IntPtr Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    public readonly struct DEVPROPKEY(Guid fmtid, uint pid)
    {
        public readonly Guid Fmtid = fmtid;
        public readonly uint Pid = pid;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SP_DEVICE_INTERFACE_DATA
    {
        public uint cbSize;
        public Guid InterfaceClassGuid;
        public uint Flags;
        public IntPtr Reserved;
    }

    [DllImport("setupapi.dll", EntryPoint = "SetupDiGetClassDevsW", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern IntPtr SetupDiGetClassDevs(IntPtr classGuid, string? enumerator, IntPtr hwndParent, uint flags);

    [DllImport("setupapi.dll", EntryPoint = "SetupDiGetClassDevsW", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, string? enumerator, IntPtr hwndParent, uint flags);

    [DllImport("setupapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

    [DllImport("setupapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetupDiEnumDeviceInfo(IntPtr deviceInfoSet, uint memberIndex, ref SP_DEVINFO_DATA deviceInfoData);

    [DllImport("setupapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetupDiEnumDeviceInterfaces(
        IntPtr deviceInfoSet, IntPtr deviceInfoData, ref Guid interfaceClassGuid, uint memberIndex,
        ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData);

    [DllImport("setupapi.dll", EntryPoint = "SetupDiGetDeviceInterfaceDetailW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetupDiGetDeviceInterfaceDetail(
        IntPtr deviceInfoSet, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData, IntPtr deviceInterfaceDetailData,
        uint deviceInterfaceDetailDataSize, out uint requiredSize, ref SP_DEVINFO_DATA deviceInfoData);

    [DllImport("setupapi.dll", EntryPoint = "SetupDiGetDeviceRegistryPropertyW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetupDiGetDeviceRegistryProperty(
        IntPtr deviceInfoSet, ref SP_DEVINFO_DATA deviceInfoData, uint property, out uint propertyRegDataType,
        byte[] propertyBuffer, uint propertyBufferSize, out uint requiredSize);

    [DllImport("setupapi.dll", EntryPoint = "SetupDiGetDevicePropertyW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetupDiGetDeviceProperty(
        IntPtr deviceInfoSet, ref SP_DEVINFO_DATA deviceInfoData, in DEVPROPKEY propertyKey, out uint propertyType,
        byte[] propertyBuffer, uint propertyBufferSize, out uint requiredSize, uint flags);

    [DllImport("setupapi.dll", EntryPoint = "SetupDiGetDeviceInstanceIdW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetupDiGetDeviceInstanceId(
        IntPtr deviceInfoSet, ref SP_DEVINFO_DATA deviceInfoData, byte[] deviceInstanceId, uint deviceInstanceIdSize,
        out uint requiredSize);

    [DllImport("cfgmgr32.dll")]
    public static extern uint CM_Get_DevNode_Status(out uint status, out uint problemNumber, uint devInst, uint flags);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    public delegate uint CmNotifyCallback(IntPtr notify, IntPtr context, uint action, IntPtr eventData, uint eventDataSize);

    [DllImport("cfgmgr32.dll")]
    public static extern uint CM_Register_Notification(IntPtr filter, IntPtr context, CmNotifyCallback callback, out IntPtr notifyContext);

    [DllImport("cfgmgr32.dll")]
    public static extern uint CM_Unregister_Notification(IntPtr notifyContext);

    [DllImport("cfgmgr32.dll", EntryPoint = "CM_Get_DevNode_PropertyW")]
    public static extern uint CM_Get_DevNode_Property(
        uint devInst, in DEVPROPKEY propertyKey, out uint propertyType, byte[] propertyBuffer, ref uint propertyBufferSize, uint flags);

    [DllImport("cfgmgr32.dll", EntryPoint = "CM_Locate_DevNodeW", CharSet = CharSet.Unicode)]
    public static extern uint CM_Locate_DevNode(out uint devInst, string deviceId, uint flags);

    [DllImport("cfgmgr32.dll")]
    public static extern uint CM_Get_Parent(out uint parentDevInst, uint devInst, uint flags);

    [DllImport("cfgmgr32.dll", EntryPoint = "CM_Get_Device_IDW")]
    public static extern uint CM_Get_Device_ID(uint devInst, byte[] buffer, uint bufferLength, uint flags);

    // QueryDisplayConfig, from wingdi.h.
    public const uint QDC_ONLY_ACTIVE_PATHS = 0x2;
    public const int ERROR_SUCCESS = 0;
    public const int ERROR_INSUFFICIENT_BUFFER = 122;
    public const int DISPLAYCONFIG_MODE_INFO_SIZE = 64;

    [DllImport("user32.dll")]
    public static extern int GetDisplayConfigBufferSizes(uint flags, out uint numPathArrayElements, out uint numModeInfoArrayElements);

    [DllImport("user32.dll")]
    public static extern int QueryDisplayConfig(
        uint flags, ref uint numPathArrayElements, byte[] pathArray, ref uint numModeInfoArrayElements, byte[] modeInfoArray,
        IntPtr currentTopologyId);

    // The packet is a blittable array, so Windows writes the reply into it.
    [DllImport("user32.dll")]
    public static extern int DisplayConfigGetDeviceInfo(byte[] requestPacket);

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern SafeFileHandle CreateFile(
        string fileName, uint desiredAccess, uint shareMode, IntPtr securityAttributes, uint creationDisposition,
        uint flagsAndAttributes, IntPtr templateFile);

    // GUID_DEVINTERFACE_DISK and GUID_DEVCLASS_NET (#585).
    public static readonly Guid GuidDevInterfaceDisk = new("53f56307-b6bf-11d0-94f2-00a0c91efb8b");
    public static readonly Guid GuidDevClassNet = new("4d36e972-e325-11ce-bfc1-08002be10318");

    // IOCTL_DISK_PERFORMANCE from ntdddisk.h: FILE_ANY_ACCESS, so a handle opened with no access rights is enough (#585).
    public const uint IoctlDiskPerformance = 0x70020;
    public const uint FILE_SHARE_READ = 0x1;
    public const uint DICS_FLAG_GLOBAL = 0x1;
    public const uint DIREG_DRV = 0x2;
    public const uint KEY_READ = 0x20019;

    [DllImport("setupapi.dll", SetLastError = true)]
    public static extern IntPtr SetupDiOpenDevRegKey(
        IntPtr deviceInfoSet, ref SP_DEVINFO_DATA deviceInfoData, uint scope, uint hwProfile, uint keyType, uint samDesired);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool DeviceIoControl(
        SafeFileHandle device, uint ioControlCode, byte[] inBuffer, int inBufferSize, byte[] outBuffer,
        int outBufferSize, out int bytesReturned, IntPtr overlapped);
}
