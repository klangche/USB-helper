using System.Text.RegularExpressions;

namespace UsbHelper.Core.Detection;

/// <summary>
/// Names a hub or device that reports no product name of its own (#591), the same way on every system: from the public
/// USB ID list by its vendor and product id. The tree shows the vendor's first word and the product, a hub as "HUB
/// Microchip USB 2.0" (#648, #675). The full name ("Microchip Technology USB 2.0 Hub") is kept in
/// <see cref="UsbNode.ListName"/> for the hover, and the system's own name ("Generic USB Hub", "USB hub") in
/// <see cref="UsbNode.SystemName"/>. Nothing listed: the node is unchanged.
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
            ? node.Kind == UsbNodeKind.Hub
                ? Named(node, HubName(FirstWord(ShortVendor(vendorName)), productName), ShortVendor(vendorName), productName)
                : Named(node, Join(FirstWord(ShortVendor(vendorName)), productName), ShortVendor(vendorName), productName)
            : node;

    // A hub says so first, then its maker and USB version: "HUB Microchip USB 2.0" (owner, #675). The version tells a USB 3
    // hub's two halves apart; a product with none, or only a part number ("USB4715"), gives "HUB Microchip".
    internal static string HubName(string maker, string product) =>
        Regex.Match(product, @"\bUSB\s?(\d(?:\.\d)?)(?![\w.])", RegexOptions.IgnoreCase) is { Success: true } version
            ? $"HUB {maker} USB {version.Groups[1].Value}"
            : $"HUB {maker}";

    /// <summary>
    /// A USB controller named from the public PCI ID list by its PCI vendor and device id (#645), on every system that
    /// reads them: Windows from the instance id, macOS from the controller's PCI device (Intel Macs). The tree name drops
    /// the words every controller has ("xHCI Host Controller"): "Intel 600 Series Chipset Family USB 3.2 Gen 2x2 (20Gbs)".
    /// No PCI ids (Apple silicon) or not listed: the node is unchanged.
    /// </summary>
    public static UsbNode FromPciList(UsbNode node, int? vendor, int? device) =>
        vendor is { } vendorId && device is { } deviceId && HardwareIds.Pci.Find(vendorId, deviceId) is ({ } vendorName, { } productName)
            ? Named(node, Join(PciShortVendor(vendorName), ShortController(productName)), ShortVendor(vendorName), productName)
            : node;

    private static UsbNode Named(UsbNode node, string shortName, string vendor, string product) => node with
    {
        Name = shortName,
        ListName = Join(vendor, product),
        SystemName = node.SystemName ?? node.Name,
    };

    // "Advanced Micro Devices, Inc. [AMD]" → "AMD": the PCI list gives a vendor's short name in brackets. (The USB list
    // uses brackets for notes such as "[hex]", so there the first word is used.)
    private static string PciShortVendor(string vendor) =>
        Regex.Match(vendor, @"\[([^\[\]]+)\]\s*$") is { Success: true } bracket ? bracket.Groups[1].Value.Trim() : FirstWord(ShortVendor(vendor));

    // "Raphael/Granite Ridge USB 3.1 xHCI" → "Raphael/Granite Ridge USB 3.1"; "Rembrandt USB4 XHCI controller #2" →
    // "Rembrandt USB4 #2". EHCI, OHCI and UHCI stay: they tell a chip's companion controllers apart ("Wildcat Point-LP USB
    // EHCI" next to its xHCI). Names such as "USB Controller (EHCI)" are left whole. Nothing left: the name is kept.
    private static string ShortController(string product) =>
        Regex.Replace(product, @"(?:\s+xhci)?(?:\s+host)?(?:\s+controller)?(?=(?:\s+#\d+)?$)", "", RegexOptions.IgnoreCase) is { Length: > 0 } shorter
            ? shorter
            : product;

    // "Microchip Technology" → "Microchip"; "Carry Computer Eng." → "Carry".
    private static string FirstWord(string vendor) => vendor.Split(' ')[0].TrimEnd(',', '.', '&') is { Length: > 0 } word ? word : vendor;

    // "HP" + "HP4470C" is "HP4470C": a product that already starts with the vendor's first word is named alone.
    private static string Join(string vendor, string product) =>
        product.StartsWith(vendor.Split(' ')[0], StringComparison.OrdinalIgnoreCase) ? product : $"{vendor} {product}";

    /// <summary>"Genesys Logic, Inc." → "Genesys Logic"; "Realtek Semiconductor Corp." → "Realtek Semiconductor".</summary>
    public static string ShortVendor(string vendor)
    {
        // "Microchip Technology, Inc. (formerly SMSC)": a note in brackets at the end is not part of the name.
        var name = Regex.Replace(vendor, @"\s*[(\[][^()\[\]]*[)\]]\s*$", "").Trim() is { Length: > 0 } unbracketed ? unbracketed : vendor.Trim();
        // "Genesys Logic, Inc.": the part after the comma is only the company kind. "Wiener, Plein & Baus" is kept whole.
        if (name.IndexOf(',') is var comma and > 0 && IsEnding(name[(comma + 1)..]))
        {
            name = name[..comma];
        }
        // Endings, also several ("Elmeg GmbH & Co." → "Elmeg"), longest first so " Co.Ltd" goes before " Ltd".
        for (var shortened = true; shortened;)
        {
            name = name.TrimEnd(' ', ',', '&');
            shortened = false;
            foreach (var ending in CompanyEndings.OrderByDescending(ending => ending.Length))
            {
                if (name.Length > ending.Length && name.EndsWith(ending, StringComparison.OrdinalIgnoreCase))
                {
                    name = name[..^ending.Length];
                    shortened = true;
                    break;
                }
            }
        }
        return name;
    }

    // " Inc.", " Ltd" or " Co., Ltd": made only of company endings.
    private static bool IsEnding(string text) =>
        text.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries) is { Length: > 0 } words
        && words.All(word => CompanyEndings.Any(ending => ending.Trim().Equals(word, StringComparison.OrdinalIgnoreCase)
            || ending.Trim().Equals(word + ".", StringComparison.OrdinalIgnoreCase)));
}
