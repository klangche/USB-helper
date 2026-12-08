using System.IO.Compression;
using System.Text;

namespace UsbHelper.Core.Detection;

/// <summary>
/// Vendor and product names from the public ID lists (#590): <c>usb.ids</c> (linux-usb.org) and <c>pci.ids</c>
/// (pci-ids.ucw.cz), embedded gzipped and read on first use. <c>release/hardware-ids.sh</c> refreshes them.
/// </summary>
public sealed class HardwareIds
{
    private readonly Dictionary<int, (string Name, Dictionary<int, string> Products)> vendors;

    private HardwareIds(Dictionary<int, (string, Dictionary<int, string>)> vendors) => this.vendors = vendors;

    private static readonly Lazy<HardwareIds> usb = new(() => Embedded("usb.ids.gz"));
    private static readonly Lazy<HardwareIds> pci = new(() => Embedded("pci.ids.gz"));

    /// <summary>USB vendor and product ids.</summary>
    public static HardwareIds Usb => usb.Value;

    /// <summary>PCI vendor and device ids.</summary>
    public static HardwareIds Pci => pci.Value;

    /// <summary>The vendor's and the product's name; each null when the list does not have it.</summary>
    public (string? Vendor, string? Product) Find(int vendor, int product) =>
        vendors.TryGetValue(vendor, out var entry)
            ? (entry.Name, entry.Products.TryGetValue(product, out var name) ? name : null)
            : (null, null);

    /// <summary>
    /// Reads the shared format of both lists: "vvvv  vendor", then "\tpppp  product" lines. Deeper lines (interfaces,
    /// subsystems), comments and the sections after the vendors ("C 09  Hub" and its lines) are skipped.
    /// </summary>
    public static HardwareIds Parse(TextReader reader)
    {
        var vendors = new Dictionary<int, (string, Dictionary<int, string>)>();
        Dictionary<int, string>? products = null;
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] == '#' || line.StartsWith("\t\t", StringComparison.Ordinal))
            {
                continue;
            }
            if (line[0] == '\t')
            {
                if (products != null && Entry(line.AsSpan(1)) is var (id, name))
                {
                    products.TryAdd(id, name);
                }
                continue;
            }
            products = null; // A section that is not a vendor ("C 09  Hub") owns the lines below it.
            if (Entry(line) is var (vendor, vendorName))
            {
                products = [];
                vendors.TryAdd(vendor, (vendorName, products));
            }
        }
        return new HardwareIds(vendors);
    }

    // "0bda  Realtek": four hex digits, two spaces, the name.
    private static (int Id, string Name)? Entry(ReadOnlySpan<char> line) =>
        line.Length > 6 && line[4] == ' ' && line[5] == ' '
            && int.TryParse(line[..4], System.Globalization.NumberStyles.AllowHexSpecifier, null, out var id)
            ? (id, line[6..].Trim().ToString())
            : null;

    private static HardwareIds Embedded(string resource)
    {
        using var stream = typeof(HardwareIds).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"Embedded resource {resource} is missing.");
        using var reader = new StreamReader(new GZipStream(stream, CompressionMode.Decompress), Encoding.UTF8);
        return Parse(reader);
    }
}
