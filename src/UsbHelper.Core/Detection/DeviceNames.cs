namespace UsbHelper.Core.Detection;

/// <summary>
/// Names a hub or device that reports no product name of its own (#591), the same way on every system: from the public
/// USB ID list by its vendor and product id, as "&lt;vendor&gt; &lt;product&gt;" ("Genesys Logic Hub"). The system's own
/// name ("Generic USB Hub", "USB hub") is kept in <see cref="UsbNode.SystemName"/>. Nothing listed: the node is unchanged.
/// </summary>
public static class DeviceNames
{
    // Endings that only say what kind of company it is.
    private static readonly string[] CompanyEndings = [" Corporation", " Corp.", " Corp", " Inc.", " Inc", " Co.", " Ltd.", " Ltd", " GmbH", " AG"];

    /// <summary>The node named from the list, or the node itself when its ids are unknown or not listed.</summary>
    public static UsbNode FromList(UsbNode node) =>
        node is { VendorId: { } vendor, ProductId: { } product }
        && HardwareIds.Usb.Find(vendor, product) is ({ } vendorName, { } productName)
            ? node with { Name = $"{ShortVendor(vendorName)} {productName}", SystemName = node.SystemName ?? node.Name }
            : node;

    /// <summary>"Genesys Logic, Inc." → "Genesys Logic"; "Realtek Semiconductor Corp." → "Realtek Semiconductor".</summary>
    public static string ShortVendor(string vendor)
    {
        var name = vendor.Split(',')[0].Trim();
        foreach (var ending in CompanyEndings)
        {
            if (name.Length > ending.Length && name.EndsWith(ending, StringComparison.OrdinalIgnoreCase))
            {
                return name[..^ending.Length].TrimEnd();
            }
        }
        return name;
    }
}
