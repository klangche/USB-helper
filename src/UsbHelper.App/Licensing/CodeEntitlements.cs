using System.Security.Cryptography;
using System.Text;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.Diagnostics;

namespace UsbHelper.App.Licensing;

/// <summary>The outcome of <see cref="CodeEntitlements.Unlock"/>.</summary>
public enum UnlockResult
{
    Unlocked,
    NoMatch,
    /// <summary>This build has no keys, so no code unlocks.</summary>
    NotAvailable,
}

/// <summary>
/// Entitlements from an email and an unlock code (#234), kept in settings.json and checked offline at every start.
/// No network calls.
/// </summary>
public sealed class CodeEntitlements : IEntitlements
{
    private readonly IReadOnlyDictionary<int, byte[]> keys;
    private readonly SettingsViewModel settings;
    private readonly byte[] publicKey;
    private int features;

    /// <param name="keys">The secrets by keyId: <see cref="LicenceKeys.All"/> in the app, a test secret in tests.</param>
    /// <param name="freeUnlock"><see cref="BuildInfo.FreeUnlock"/> in the app: every feature is unlocked without a code (#238).</param>
    public CodeEntitlements(IReadOnlyDictionary<int, byte[]> keys, SettingsViewModel settings, EventLog log, bool freeUnlock = false, byte[]? publicKey = null)
    {
        this.keys = keys;
        this.publicKey = publicKey ?? ProServer.PublicKey;
        this.settings = settings;
        FreeUnlock = freeUnlock;
        StorePro = settings.StoreProOwned;
        if (settings.LicenceEmail is { } email && settings.LicenceCode is { } code)
        {
            features = Verify(email, code) ?? 0;
            // This start message leaves the email out; MainViewModel logs the licensed email separately (#230).
            log.Add(features != 0 ? "Extra features unlocked by the saved unlock code" : "The saved unlock code does not match its email in this build; extra features locked");
        }
    }

    public event EventHandler? Changed;

    /// <summary>False in a build without keys (local and fork builds).</summary>
    public bool CodesAvailable => keys.Count > 0 || publicKey.Length > 0;

    /// <summary>True in a free-unlock build (#238): every feature is unlocked, with or without a code.</summary>
    public bool FreeUnlock { get; }

    /// <summary>Only a personal code licenses an email; a free-unlock build alone does not.</summary>
    public string? LicensedTo => features != 0 ? settings.LicenceEmail : null;

    /// <summary>A saved or once retired code, so the retired list is worth fetching: an unblocked code unlocks again.</summary>
    public bool ChecksRetired => settings.LicenceCode != null || settings.RetiredCodes.Count > 0;

    /// <summary>True once the Store said this user owns the add-on "USB-Helper Pro" (#724); saved, never locked again.</summary>
    public bool StorePro { get; private set; }

    public bool IsUnlocked(Feature feature) =>
        FreeUnlock || (StorePro && feature == Feature.Pro) || (features & (int)feature) == (int)feature;

    /// <summary>The Store says the add-on is owned (#724): Pro unlocks and stays unlocked at every later start.</summary>
    public void StoreOwned()
    {
        if (!StorePro)
        {
            StorePro = true;
            settings.StoreProBought();
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>A GitHub sign-in just unlocked: betas stay off until chosen.</summary>
    public void SignedIn() => settings.NoBetasByDefault();

    /// <summary>
    /// The server's list of retired codes: saved, so it also holds offline. A code on it locks; one no longer on it works again.
    /// </summary>
    public void Retire(IReadOnlyList<string> hashes)
    {
        settings.Retired(hashes);
        var now = settings.LicenceEmail is { } email && settings.LicenceCode is { } code ? Verify(email, code) ?? 0 : 0;
        if (now != features)
        {
            features = now;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    // A signed code or an older one; null when it does not match its email or is retired.
    private int? Verify(string email, string code)
    {
        var signed = code.Trim().StartsWith(SignedCode.Prefix, StringComparison.Ordinal);
        var found = signed ? SignedCode.Verify(publicKey, email, code) : UnlockCode.Verify(keys, email, code);
        if (found == null)
        {
            return null;
        }
        var canonical = (signed ? SignedCode.Canonical(code) : UnlockCode.Canonical(code))!;
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
        return settings.RetiredCodes.Contains(hash) ? null : found;
    }

    /// <summary>Unlocks and saves the pair when the code matches the email; a wrong pair changes and saves nothing.</summary>
    public UnlockResult Unlock(string email, string code)
    {
        if (!CodesAvailable)
        {
            return UnlockResult.NotAvailable;
        }
        if (Verify(email, code) is not { } unlocked)
        {
            return UnlockResult.NoMatch;
        }
        features = unlocked;
        settings.Licence(email.Trim(), code.Trim());
        Changed?.Invoke(this, EventArgs.Empty);
        return UnlockResult.Unlocked;
    }

    /// <summary>Locks the features again (none in a <see cref="FreeUnlock"/> build) and forgets the saved pair.</summary>
    public void Remove()
    {
        features = 0;
        settings.Licence(null, null);
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
