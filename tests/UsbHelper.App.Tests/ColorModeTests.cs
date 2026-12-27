using Avalonia;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Threading;
using UsbHelper.App.Settings;
using UsbHelper.App.ViewModels;

namespace UsbHelper.App.Tests;

/// <summary>Runs alone: a headless app takes over Avalonia's one UI thread while it is up.</summary>
[CollectionDefinition("Headless", DisableParallelization = true)]
public class HeadlessCollection;

/// <summary>Follow system, Light and Dark in Settings really change the app (the choice was once dropped as "no change").</summary>
[Collection("Headless")]
public class ColorModeTests
{
    /// <summary>Real drawing (Skia), so a test can look at the pixels, as the screenshot test does.</summary>
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });

    [Fact]
    public async Task ChoosingLightOrDarkChangesTheColoursOfThePageAndTheDialogs()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var settings = new SettingsViewModel();
            var app = (App)Application.Current!;
            app.FollowColorMode(settings);
            var window = new MainWindow();
            window.ThemeDialogs(design: true);
            window.Show();
            var page = (Avalonia.Controls.Control)Avalonia.Controls.ControlExtensions.FindControl<DesignShell>(window, "DesignRoot")!;
            var dialogs = Avalonia.Controls.ControlExtensions.FindControl<Avalonia.Controls.Panel>(window, "DialogLayer")!;

            foreach (var (dark, choose) in new (bool, Action)[] { (true, () => settings.IsDarkMode = true), (false, () => settings.IsLightMode = true) })
            {
                choose();
                Dispatcher.UIThread.RunJobs();

                Assert.Equal(dark, IsDark(page, "V2Surface"));
                Assert.Equal(dark, IsDark(dialogs, "V2Surface"));
            }
            window.Close();
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheChosenIconReachesTheOpenWindowAndNewOnes()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var settings = new SettingsViewModel { Icons = [.. BuiltInIcon.All, new("Second", "Second", "usb-helper.ico", null)] };
            var app = (App)Application.Current!;
            var window = new Avalonia.Controls.Window();
            window.Show();
            app.FollowAppIcon(settings);
            settings.IconIndex = 1;

            var later = new Avalonia.Controls.Window();
            later.Show();
            Dispatcher.UIThread.RunJobs();

            Assert.NotNull(later.Icon);
            later.Close();
            window.Close();
        }, CancellationToken.None);
    }

    // The Settings tab and the Settings popup can be open at once: both show the choice, and neither unticks the other.
    [Fact]
    public async Task TheSettingsPopupAndTheTabBothShowTheChosenColours()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var settings = new SettingsViewModel();
            var tab = new SettingsWindow { DataContext = settings };
            var popup = new SettingsWindow { DataContext = settings };
            var window = new Avalonia.Controls.Window { Content = new Avalonia.Controls.StackPanel { Children = { tab, popup } } };
            window.Show();
            Dispatcher.UIThread.RunJobs();

            settings.IsDarkMode = true;
            Dispatcher.UIThread.RunJobs();

            Assert.All(new[] { tab, popup }, each =>
                Assert.Equal([false, false, true], Avalonia.Controls.ControlExtensions.FindControl<Avalonia.Controls.StackPanel>(each, "ColorModes")!
                    .Children.OfType<Avalonia.Controls.RadioButton>().Select(button => button.IsChecked == true)));
            window.Close();
        }, CancellationToken.None);
    }

    [Fact]
    public void EverySettingCountsAsAChange()
    {
        foreach (var property in typeof(AppSettings).GetProperties().Where(property => property.CanWrite))
        {
            var changed = new AppSettings();
            property.SetValue(changed, property.PropertyType == typeof(bool) ? !(bool)property.GetValue(changed)!
                : property.PropertyType == typeof(string) ? "other" : (object)new[] { "other" });

            Assert.False(SettingsViewModel.Same(new AppSettings(), changed), property.Name);
        }
    }

    private static bool IsDark(Avalonia.Controls.Control control, string key)
    {
        Assert.True(Avalonia.Controls.ResourceNodeExtensions.TryFindResource(control, key, control.ActualThemeVariant, out var found), key);
        var colour = ((ISolidColorBrush)found!).Color;
        return colour.R + colour.G + colour.B < 384;
    }
}
