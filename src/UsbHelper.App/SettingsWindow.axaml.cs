using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using UsbHelper.App.Resources;
using UsbHelper.App.ViewModels;

namespace UsbHelper.App;

public partial class SettingsWindow : InAppDialog
{
    private SettingsViewModel? watched;

    public SettingsWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            Watch(DataContext as SettingsViewModel);
            ShowLogo();
        };
        Closed += (_, _) =>
        {
            (DataContext as SettingsViewModel)?.KeepPreviewedLogos(); // #360: an inverted copy shown is kept.
            Watch(null);
            ShowLogo(); // No view model watched: disposes the bitmap.
        };
    }

    // Follows the logo of one view model at a time.
    private void Watch(SettingsViewModel? settings)
    {
        if (watched != null)
        {
            watched.PropertyChanged -= LogoChanged;
        }
        watched = settings;
        if (watched != null)
        {
            watched.PropertyChanged += LogoChanged;
        }
    }

    private SettingsViewModel Settings => (SettingsViewModel)DataContext!;

    /// <summary>The main window's unlock popup content (#238), for the licence button.</summary>
    public UnlockViewModel? Unlock
    {
        get => unlock;
        init
        {
            unlock = value;
            if (value != null)
            {
                value.PropertyChanged += (_, _) => ShowLicence();
            }
            ShowLicence();
        }
    }

    private readonly UnlockViewModel? unlock;

    /// <summary>The update check, for the Updates group's button; without it the button is not shown.</summary>
    public UpdateViewModel? Update
    {
        init
        {
            UpdateRow.DataContext = value;
            UpdateRow.IsVisible = value != null;
        }
    }

    // The button says Unlock or License, and the text beside it who it is unlocked to.
    private void ShowLicence()
    {
        LicenceButton.Content = unlock?.FeaturesUnlocked == true ? Strings.LicenceOpen : Strings.UnlockOpen;
        LicenceText.Text = unlock?.UnlockedText;
        LicenceButton.IsEnabled = unlock != null;
        LicenceButton.IsVisible = unlock?.StoreOwned != true; // Bought in the Store: nothing to open.
    }

    /// <summary>Reads a philosophy file by name and text and says what it is or what is wrong (#376).</summary>
    public Func<string, string, string>? TestPhilosophyFile { get; init; }

    /// <summary>Compares this computer's setup with another's (#523): the file's name and text to the result.</summary>
    public Func<string, string, string>? CompareSetupFile { get; init; }

    private void LogoChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SettingsViewModel.LogoPreview))
        {
            ShowLogo();
        }
    }

    // Read into memory, so the file is not held open and the next import can replace it. A file that cannot be read
    // shows no preview. The previous bitmap is disposed.
    private void ShowLogo()
    {
        (LogoImage.Source as Bitmap)?.Dispose();
        LogoImage.Source = null;
        if (watched?.LogoPreview is not { } path)
        {
            return;
        }
        try
        {
            using var stream = new MemoryStream(File.ReadAllBytes(path));
            LogoImage.Source = new Bitmap(stream);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    // Test a philosophy file... (#376): pick a .yaml file, read it as the database would, and show the result.
    private async void TestPhilosophy(object? sender, RoutedEventArgs e)
    {
        var files = await TopLevel.GetTopLevel(this)!.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Strings.TestPhilosophyButton,
            FileTypeFilter = [new FilePickerFileType("YAML") { Patterns = ["*.yaml"] }],
        });
        if (files.Count == 0 || TestPhilosophyFile == null)
        {
            return;
        }
        try
        {
            await using var stream = await files[0].OpenReadAsync();
            using var reader = new StreamReader(stream);
            TestPhilosophyResult.Text = TestPhilosophyFile(files[0].Name, await reader.ReadToEndAsync());
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            TestPhilosophyResult.Text = error.Message;
        }
    }

    // Compare with a setup file... (#523): pick another machine's setup.json and show how the ratings differ.
    private async void CompareSetup(object? sender, RoutedEventArgs e)
    {
        var files = await TopLevel.GetTopLevel(this)!.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Strings.CompareSetupButton,
            FileTypeFilter = [new FilePickerFileType("JSON") { Patterns = ["*.json"] }],
        });
        if (files.Count == 0 || CompareSetupFile == null)
        {
            return;
        }
        try
        {
            await using var stream = await files[0].OpenReadAsync();
            using var reader = new StreamReader(stream);
            CompareSetupResult.Text = CompareSetupFile(files[0].Name, await reader.ReadToEndAsync());
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            CompareSetupResult.Text = error.Message;
        }
    }

    private async void ChooseLogo(object? sender, RoutedEventArgs e)
    {
        var files = await TopLevel.GetTopLevel(this)!.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Strings.SettingsChooseLogo,
            FileTypeFilter = [new FilePickerFileType(Strings.LogoFileType) { Patterns = ["*.svg", "*.png", "*.webp", "*.SVG", "*.PNG", "*.WEBP"] }],
        });
        var path = files.Count == 0 ? null : files[0].TryGetLocalPath();
        // Cancel in the crop window keeps the previous logo (#241).
        if (path != null && Settings.StartCrop(path) is { } crop && await Crop(crop))
        {
            Settings.ImportLogo(path, crop.Crop);
        }
    }

    private async void AdjustCrop(object? sender, RoutedEventArgs e)
    {
        if (Settings.AdjustCrop() is { } crop && await Crop(crop))
        {
            Settings.Recrop(crop.Crop);
        }
    }

    private Task<bool> Crop(LogoCropViewModel crop) => new LogoCropWindow { DataContext = crop }.ShowDialog<bool>(this);

    private void RemoveLogo(object? sender, RoutedEventArgs e) => Settings.RemoveLogo();

    // The theme logo offers (#340): each button's data context is its theme's offer.
    private static ThemeLogoViewModel? Offer(object? sender) => (sender as Control)?.DataContext as ThemeLogoViewModel;

    private void InvertThemeLogo(object? sender, RoutedEventArgs e) => Offer(sender)?.Invert();

    private void KeepInvertedLogo(object? sender, RoutedEventArgs e) => Offer(sender)?.KeepInverted();

    private void CancelInvertedLogo(object? sender, RoutedEventArgs e) => Offer(sender)?.CancelInvert();

    private void RemoveThemeLogo(object? sender, RoutedEventArgs e) => Offer(sender)?.Remove();

    // The same file picker and crop window as the logo (#241), saved as that theme's logo.
    private async void UploadThemeLogo(object? sender, RoutedEventArgs e)
    {
        if (Offer(sender) is not { } offer)
        {
            return;
        }
        var files = await TopLevel.GetTopLevel(this)!.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = offer.UploadLabel,
            FileTypeFilter = [new FilePickerFileType(Strings.LogoFileType) { Patterns = ["*.svg", "*.png", "*.webp", "*.SVG", "*.PNG", "*.WEBP"] }],
        });
        var path = files.Count == 0 ? null : files[0].TryGetLocalPath();
        if (path != null && Settings.StartCrop(path) is { } crop && await Crop(crop))
        {
            offer.Upload(path, crop.Crop);
        }
    }

    private void ChooseStandardIcon(object? sender, RoutedEventArgs e) => Settings.ChooseIcon("Standard");

    private void ChooseTextIcon(object? sender, RoutedEventArgs e) => Settings.ChooseIcon("Text");

    // The tile picks the saved picture, or asks for one when there is none.
    private void ChooseOwnIcon(object? sender, RoutedEventArgs e)
    {
        if (Settings.HasOwnIcon)
        {
            Settings.ChooseIcon("Own");
        }
        else
        {
            ChangeOwnIcon(sender, e);
        }
    }

    private async void ChangeOwnIcon(object? sender, RoutedEventArgs e)
    {
        var files = await TopLevel.GetTopLevel(this)!.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Strings.SettingsIconChange,
            FileTypeFilter = [new FilePickerFileType(Strings.LogoFileType) { Patterns = ["*.svg", "*.png", "*.webp", "*.SVG", "*.PNG", "*.WEBP"] }],
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path)
        {
            Settings.ImportIcon(path);
        }
    }

    private void RemoveOwnIcon(object? sender, RoutedEventArgs e) => Settings.RemoveIcon();

    private void OpenUnlock(object? sender, RoutedEventArgs e)
    {
        if (Unlock != null)
        {
            UnlockWindow.Open(this, Unlock);
        }
    }

    // The welcome popup again; in the Settings tab as in the popup, it opens on the main window.
    private async void OpenWelcome(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is MainWindow window)
        {
            await window.ShowWelcome();
        }
    }

    private void CloseWindow(object? sender, RoutedEventArgs e) => Close();
}
