namespace UsbHelper.Core.Detection;

/// <summary>
/// Names a hub or device that reports no product name of its own (#591), the same way on every system: from the public
/// USB ID list by its vendor and product id, as "&lt;vendor&gt; &lt;product&gt;" ("Genesys Logic Hub"). The system's own
/// name ("Generic USB Hub", "USB hub") is kept in <see cref="UsbNode.SystemName"/>. Nothing listed: the node is unchanged.
/// </summary>
public static class DeviceNames
{
    // Endings that only say what kind of company it is.
    private static readonly string[] CompanyEndings =
        [" Corporation", " Corp.", " Corp", " Incorporated", " Inc.", " Inc", " Co.", " Co", " Co.Ltd", " Ltd.", " Ltd", " Limited", " LLC", " GmbH", " AG"];

    /// <summary>The node named from the list, or the node itself when its ids are unknown or not listed.</summary>
    public static UsbNode FromList(UsbNode node) =>
        node is { VendorId: { } vendor, ProductId: { } product }
        && HardwareIds.Usb.Find(vendor, product) is ({ } vendorName, { } productName)
            ? node with { Name = Join(ShortVendor(vendorName), productName), SystemName = node.SystemName ?? node.Name }
            : node;

    // "HP" + "HP4470C" is "HP4470C": a product that already starts with the vendor's first word is named alone.
    private static string Join(string vendor, string product) =>
        product.StartsWith(vendor.Split(' ')[0], StringComparison.OrdinalIgnoreCase) ? product : $"{vendor} {product}";

    /// <summary>"Genesys Logic, Inc." → "Genesys Logic"; "Realtek Semiconductor Corp." → "Realtek Semiconductor".</summary>
    public static string ShortVendor(string vendor)
    {
        var name = vendor.Trim();
        // "Genesys Logic, Inc.": the part after the comma is only the company kind. "Wiener, Plein & Baus" is kept whole.
        if (name.IndexOf(',') is var comma and > 0 && IsEnding(" " + name[(comma + 1)..].Trim()))
        {
            name = name[..comma].TrimEnd();
        }
        // Longest ending first, so " Co.Ltd" goes before " Ltd"; one pass, so "Altium Limited" stays "Altium".
        foreach (var ending in CompanyEndings.OrderByDescending(ending => ending.Length))
        {
            if (name.Length > ending.Length && name.EndsWith(ending, StringComparison.OrdinalIgnoreCase))
            {
                return name[..^ending.Length].TrimEnd();
            }
        }
        return name;
    }

    // " Inc.", " Ltd." or a pair such as " Co. Ltd.": made only of company endings.
    private static bool IsEnding(string text) =>
        text.Split(' ', StringSplitOptions.RemoveEmptyEntries) is { Length: > 0 } words
        && words.All(word => CompanyEndings.Any(ending => ending.Trim().Equals(word, StringComparison.OrdinalIgnoreCase)
            || ending.Trim().Equals(word + ".", StringComparison.OrdinalIgnoreCase)));
}
