namespace UsbHelper.Detection.Linux.Tests;

/// <summary>A folder laid out as /sys: devices under their controller, linked from bus/usb/devices.</summary>
internal sealed class FakeSysfs : IDisposable
{
    public string Root { get; } = Directory.CreateTempSubdirectory("usbh-sysfs-").FullName;

    public FakeSysfs() => Directory.CreateDirectory(Path.Combine(Root, "bus", "usb", "devices"));

    public string Controller(string name, params (string File, string Value)[] files) => Write(Path.Combine(Root, "devices", name), files);

    /// <summary>A root hub (usb1) or a device (1-1.4) below <paramref name="parent"/>.</summary>
    public string Device(string parent, string name, params (string File, string Value)[] files)
    {
        var path = Write(Path.Combine(parent, name), files);
        Link(Path.Combine(Root, "bus", "usb", "devices", name), path);
        return path;
    }

    /// <summary>A relative link, as sysfs makes them.</summary>
    public static void Link(string link, string target) =>
        Directory.CreateSymbolicLink(link, Path.GetRelativePath(Path.GetDirectoryName(link)!, target));

    /// <summary>The port folder of a hub, inside its interface folder: 1-0:1.0/usb1-port2 or 1-1:1.0/1-1-port2.</summary>
    public static string Port(string hub, int number, params (string File, string Value)[] files)
    {
        var name = Path.GetFileName(hub);
        var root = name.StartsWith("usb", StringComparison.Ordinal);
        return Write(Path.Combine(hub, $"{(root ? name[3..] + "-0" : name)}:1.0", $"{name}-port{number}"), files);
    }

    public static void Interface(string device, int number, string interfaceClass) =>
        Write(Path.Combine(device, $"{Path.GetFileName(device)}:1.{number}"), [("bInterfaceClass", interfaceClass)]);

    private static string Write(string path, (string File, string Value)[] files)
    {
        Directory.CreateDirectory(path);
        foreach (var (file, value) in files)
        {
            File.WriteAllText(Path.Combine(path, file), value + "\n"); // sysfs ends every value with a newline
        }
        return path;
    }

    public void Dispose() => Directory.Delete(Root, recursive: true);
}
