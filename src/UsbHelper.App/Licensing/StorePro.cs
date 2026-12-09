namespace UsbHelper.App.Licensing;

/// <summary>
/// The free add-on "USB-Helper Pro" in the Microsoft Store (#724): owning it unlocks <see cref="Feature.Pro"/>. Anyone who
/// got it while it was free keeps it when it gets a price. Only the Store app (the MSIX, #718) asks the Store.
/// </summary>
public interface IStorePro
{
    /// <summary>True when this user owns the add-on, false when not, null when the Store could not answer.</summary>
    Task<bool?> OwnedAsync();

    /// <summary>
    /// Opens the Store's own dialog for the add-on over <paramref name="window"/> (its native handle). True when the user
    /// owns it afterwards, false when they closed the dialog, null when the Store could not be reached.
    /// </summary>
    Task<bool?> GetAsync(nint window);
}

public static class StorePro
{
    /// <summary>The add-on's Store ID in Partner Center (product ID "pro", durable, forever).</summary>
    public const string StoreId = "9N90V0QZ5Z9H";

    /// <summary>The Store's add-on, in the Windows build only; null elsewhere.</summary>
    public static IStorePro? Create() =>
#if WINDOWS
        new WindowsStorePro();
#else
        null;
#endif
}

#if WINDOWS
[System.Runtime.Versioning.SupportedOSPlatform("windows10.0.17763.0")]
internal sealed class WindowsStorePro : IStorePro
{
    private readonly Windows.Services.Store.StoreContext context = Windows.Services.Store.StoreContext.GetDefault();
    private bool windowSet;

    public async Task<bool?> OwnedAsync()
    {
        try
        {
            var licence = await context.GetAppLicenseAsync();
            // The add-on licences are keyed by SKU ("9N90V0QZ5Z9H/0010"); its Store ID is the part before the slash.
            return licence.AddOnLicenses.Values.Any(addOn => addOn.IsActive && addOn.SkuStoreId.StartsWith(StorePro.StoreId + "/", StringComparison.Ordinal));
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public async Task<bool?> GetAsync(nint window)
    {
        try
        {
            // A desktop app tells the Store once which window its dialog belongs to: the main window, which also holds the
            // Unlock popup (an in-app dialog, #636).
            if (!windowSet)
            {
                WinRT.Interop.InitializeWithWindow.Initialize(context, window);
                windowSet = true;
            }
            var result = await context.RequestPurchaseAsync(StorePro.StoreId);
            return result.Status switch
            {
                Windows.Services.Store.StorePurchaseStatus.Succeeded or Windows.Services.Store.StorePurchaseStatus.AlreadyPurchased => true,
                Windows.Services.Store.StorePurchaseStatus.NotPurchased => false,
                _ => null,
            };
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
#endif
