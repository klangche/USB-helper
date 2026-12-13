using System.Security.Cryptography;
using System.Text;

namespace UsbHelper.App.Licensing;

/// <summary>
/// Who may switch on the test design (#751): one licensed email, compared by its SHA-256 so the address is not in the
/// source. Needs a valid unlock code too, because <see cref="IEntitlements.LicensedTo"/> is null while locked.
/// </summary>
public static class DesignTester
{
    private static readonly byte[] Hash = Convert.FromHexString("a7641553c618aa4a0ac5c1f40dfec0dfd146fb55086471dc159088778189e110");

    public static bool Allows(string? licensedTo) =>
        !string.IsNullOrWhiteSpace(licensedTo)
        && CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(licensedTo.Trim().ToLowerInvariant())), Hash);
}
