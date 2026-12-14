using System.Runtime.Versioning;

namespace UsbHelper.Detection.MacOS;

/// <summary>Reads the Mac's own <c>IOThunderboltPort</c> entries through IOKit (#579). Read-only; no administrator rights; no serial number.</summary>
[SupportedOSPlatform("macos")]
internal static class MacThunderboltPorts
{
    public static IReadOnlyList<ThunderboltPortLink> Read()
    {
        var links = new List<ThunderboltPortLink>();
        var matching = IoKit.IOServiceMatching("IOThunderboltPort");
        if (matching == IntPtr.Zero || IoKit.IOServiceGetMatchingServices(0, matching, out var iterator) != 0)
        {
            return links;
        }
        try
        {
            for (var port = IoKit.IOIteratorNext(iterator); port != 0; port = IoKit.IOIteratorNext(iterator))
            {
                try
                {
                    // Only ports of the Mac's own switch have a Socket ID (a dock's ports have none).
                    if (IoKit.Property(port, "Socket ID") is string { Length: > 0 } socket)
                    {
                        links.Add(new ThunderboltPortLink(socket,
                            RegistryEntry.Number(IoKit.Property(port, "Current Link Speed")),
                            RegistryEntry.Number(IoKit.Property(port, "Current Link Width")),
                            RegistryEntry.Number(IoKit.Property(port, "Link Bandwidth"))));
                    }
                }
                finally
                {
                    IoKit.IOObjectRelease(port);
                }
            }
        }
        finally
        {
            IoKit.IOObjectRelease(iterator);
        }
        return links;
    }
}
