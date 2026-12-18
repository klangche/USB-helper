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
    public void EveryoneGetsV2AndMayChooseV1()
    {
        var settings = new SettingsViewModel();

        Assert.True(settings.ThemesOffered);
        Assert.Equal(["V2", "V1"], settings.ThemeNames);
        Assert.Equal(AppTheme.Design, settings.ActiveTheme);
    }

    [Fact]
    public void AnOldOrUnknownThemeIdGivesV2AndV1IsKept()
    {
        Assert.Equal(AppTheme.Design, AppTheme.Resolve("default", allowRestricted: false));
        Assert.Equal(AppTheme.Design, AppTheme.Resolve("unknown", allowRestricted: false));
        Assert.Equal(AppTheme.Default, AppTheme.Resolve("v1", allowRestricted: false));
    }
}
