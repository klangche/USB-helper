using UsbHelper.App.Licensing;
using UsbHelper.App.Themes;
using UsbHelper.App.ViewModels;

namespace UsbHelper.App.Tests.Licensing;

/// <summary>The test design switch (#751) is offered to one licence only; the address itself is not in the source.</summary>
public sealed class DesignTesterTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("someone@example.com")]
    public void OtherLicencesAreRefused(string? email) => Assert.False(DesignTester.Allows(email));

    [Fact]
    public void ALockedSettingsModelOffersOnlyTheDefaultTheme()
    {
        var settings = new SettingsViewModel { ThemeIndex = 0 };

        Assert.False(settings.ThemesOffered);
        Assert.Equal(["Default"], settings.ThemeNames);
        Assert.Equal(AppTheme.Default, settings.ActiveTheme);
    }

    [Fact]
    public void ARestrictedThemeFallsBackToTheDefaultUnlessAllowed()
    {
        Assert.Equal(AppTheme.Default, AppTheme.Resolve("design", allowRestricted: false));
        Assert.Equal(AppTheme.Design, AppTheme.Resolve("design", allowRestricted: true));
        Assert.Equal(AppTheme.Default, AppTheme.Resolve("unknown", allowRestricted: true));
    }
}
