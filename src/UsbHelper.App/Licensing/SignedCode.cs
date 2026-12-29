using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace UsbHelper.App.Licensing;

/// <summary>
/// The code the Pro server gives after a GitHub sign-in: <c>UH2-</c> and base64url of the features byte and an ECDSA
/// P-256 signature over <c>USBH3|&lt;email&gt;|&lt;features&gt;</c>. The app holds only the public key, so it can check
/// a code but not make one. Older codes are <see cref="UnlockCode"/>.
/// </summary>
public static class SignedCode
{
    public const string Prefix = "UH2-";
    private const int Bytes = 65;

    /// <summary>The code as the server writes it, so a retired one cannot be retyped with spaces or padding; null when it is not one.</summary>
    public static string? Canonical(string code) => Decode(code) is { } bytes ? Prefix + Base64Url.EncodeToString(bytes) : null;

    private static byte[]? Decode(string code)
    {
        var text = code.Trim();
        return text.StartsWith(Prefix, StringComparison.Ordinal) && Base64Url.IsValid(text.AsSpan(Prefix.Length), out var length) && length == Bytes
            ? Base64Url.DecodeFromChars(text.AsSpan(Prefix.Length))
            : null;
    }

    /// <summary>The features the code unlocks for <paramref name="email"/>, or null when it does not match.</summary>
    /// <param name="publicKey">SubjectPublicKeyInfo; empty in a build without one.</param>
    public static int? Verify(byte[] publicKey, string email, string code)
    {
        if (publicKey.Length == 0 || string.IsNullOrWhiteSpace(email) || Decode(code) is not { } bytes || bytes[0] != (byte)Feature.Pro)
        {
            return null;
        }
        using var key = ECDsa.Create();
        key.ImportSubjectPublicKeyInfo(publicKey, out _);
        var message = Encoding.UTF8.GetBytes($"USBH3|{email.Trim().ToLowerInvariant()}|{bytes[0]}");
        return key.VerifyData(message, bytes.AsSpan(1), HashAlgorithmName.SHA256) ? bytes[0] : null;
    }
}
