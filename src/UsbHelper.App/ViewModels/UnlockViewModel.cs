using System.Globalization;
using UsbHelper.App.Licensing;
using UsbHelper.App.Resources;

namespace UsbHelper.App.ViewModels;

/// <summary>
/// The unlock popup (#234, #238): the email and unlock code, Unlock and Remove code; and what the top bar and the status line show about it.
/// </summary>
public sealed class UnlockViewModel : ObservableObject
{
    private readonly CodeEntitlements entitlements;
    private IStorePro? store;
    private string email = "";
    private string code = "";
    private string? message;

    public UnlockViewModel(CodeEntitlements entitlements)
    {
        this.entitlements = entitlements;
        UnlockCommand = new RelayCommand(Unlock);
        RemoveCommand = new RelayCommand(Remove);
        GetProCommand = new RelayCommand(GetPro);
        message = ShownMessage();
    }

    /// <summary>The Store's add-on "USB-Helper Pro" (#724): set in the Store app only, so there the free button asks the Store.</summary>
    public IStorePro? Store
    {
        get => store;
        set
        {
            store = value;
            OnPropertyChanged(nameof(CanGetPro));
        }
    }

    /// <summary>The main window's native handle, for the Store's dialog.</summary>
    public Func<nint> Window { get; set; } = () => 0;

    /// <summary>True while Pro is locked: "Get USB-Helper Pro (free)" is shown.</summary>
    public bool CanGetPro => !FeaturesUnlocked;

    /// <summary>The one free button: the Store's add-on in the Store app, else Pro at once.</summary>
    public RelayCommand GetProCommand { get; }

    private void GetPro()
    {
        if (store != null)
        {
            _ = GetStoreProAsync();
            return;
        }
        entitlements.TakeFreePro();
        Message = ShownMessage();
        StateChanged();
        Did?.Invoke(Strings.DidGotFreePro);
        Unlocked?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// At start, in the background: unlocks Pro when the Store says the add-on is owned. Once owned it is saved and the
    /// Store is not asked again; any other answer changes nothing.
    /// </summary>
    public async Task CheckStoreAsync()
    {
        if (store != null && !entitlements.StorePro && await store.OwnedAsync() == true)
        {
            entitlements.StoreOwned();
            Message = ShownMessage();
            StateChanged();
        }
    }

    /// <summary>Opens the Store's dialog for the add-on; once owned, Pro unlocks and the popup closes.</summary>
    public async Task GetStoreProAsync()
    {
        if (store == null)
        {
            return;
        }
        var got = await store.GetAsync(Window());
        if (got == true)
        {
            entitlements.StoreOwned();
        }
        Message = got == null ? Strings.UnlockStoreFailed : ShownMessage();
        StateChanged();
        Did?.Invoke(got == true ? Strings.DidGotStorePro : Strings.DidStoreProNotGot);
        if (got == true)
        {
            Unlocked?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Raised when a valid pair unlocked, so the popup closes.</summary>
    public event EventHandler? Unlocked;

    public string Email
    {
        get => email;
        set => SetField(ref email, value);
    }

    public string Code
    {
        get => code;
        set => SetField(ref code, value);
    }

    /// <summary>True when unlocked by a personal code: the popup then offers Remove code.</summary>
    public bool IsUnlocked => entitlements.LicensedTo is not null;

    /// <summary>True when Pro was bought in the Microsoft Store: there is then nothing to enter or remove, the popup only says so.</summary>
    public bool StoreOwned => entitlements.StorePro;

    /// <summary>The email and code fields and Unlock: while locked, and never once Pro is owned from the Store.</summary>
    public bool ShowsCodeEntry => !IsUnlocked && !StoreOwned;

    /// <summary>True when the extra features are unlocked, by a code or by a free-unlock build: the status line shows <see cref="UnlockedText"/> instead of the top bar's Unlock button.</summary>
    public bool FeaturesUnlocked => entitlements.IsUnlocked(Feature.Pro);

    /// <summary>The status line's "Unlocked to &lt;name&gt;" (the email's name part) or "Unlocked (free beta)"; null while locked.</summary>
    public string? UnlockedText =>
        entitlements.LicensedTo is { } licensedTo ? string.Format(CultureInfo.CurrentCulture, Strings.UnlockedFor, LicenceName.From(licensedTo))
        : entitlements.StorePro ? Strings.UnlockedByStore
        : entitlements.FreePro ? Strings.UnlockedFree
        : FeaturesUnlocked ? Strings.UnlockFreeBeta
        : null;

    /// <summary>The Help menu item (#688): "Unlock..." while locked, "License..." once unlocked, so it never offers to unlock what is unlocked.</summary>
    public string MenuText => FeaturesUnlocked ? Strings.MenuLicense : Strings.MenuUnlock;

    /// <summary>Who it is unlocked for, why a code was refused, or that this build takes no codes.</summary>
    public string? Message
    {
        get => message;
        private set => SetField(ref message, value);
    }

    public RelayCommand UnlockCommand { get; }

    public RelayCommand RemoveCommand { get; }

    /// <summary>Called with each user action here, for the log and the aliveness strip (#714); set by the main view model. Never the code.</summary>
    public Action<string>? Did { get; set; }

    /// <summary>Empties the fields and forgets an earlier refusal; called each time the popup opens.</summary>
    public void Reset()
    {
        Email = "";
        Code = "";
        Message = ShownMessage();
    }

    private void Unlock()
    {
        var result = entitlements.Unlock(Email, Code);
        Message = result switch
        {
            UnlockResult.Unlocked => ShownMessage(),
            UnlockResult.NoMatch => Strings.UnlockNoMatch,
            _ => Strings.UnlockNotAvailable,
        };
        StateChanged();
        Did?.Invoke(result == UnlockResult.Unlocked ? Strings.DidUnlocked : Strings.DidUnlockRefused);
        if (result == UnlockResult.Unlocked)
        {
            Unlocked?.Invoke(this, EventArgs.Empty);
        }
    }

    private void Remove()
    {
        entitlements.Remove();
        Email = "";
        Code = "";
        Message = ShownMessage();
        StateChanged();
        Did?.Invoke(Strings.DidUnlockRemoved);
    }

    private void StateChanged()
    {
        OnPropertyChanged(nameof(IsUnlocked));
        OnPropertyChanged(nameof(StoreOwned));
        OnPropertyChanged(nameof(ShowsCodeEntry));
        OnPropertyChanged(nameof(FeaturesUnlocked));
        OnPropertyChanged(nameof(UnlockedText));
        OnPropertyChanged(nameof(MenuText));
        OnPropertyChanged(nameof(CanGetPro));
    }

    // The popup names the full email (the status line shows the name only).
    private string? ShownMessage() =>
        entitlements.LicensedTo is { } licensedTo ? string.Format(CultureInfo.CurrentCulture, Strings.UnlockedFor, licensedTo)
        : entitlements.StorePro ? Strings.UnlockedByStore
        : entitlements.FreePro ? Strings.UnlockedFree
        : entitlements.FreeUnlock ? Strings.UnlockFreeBeta
        : store != null || entitlements.CodesAvailable ? null
        : Strings.UnlockNotAvailable;
}
