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
    public void EveryoneGetsV2AndItIsTheOnlyThemeOffered()
    {
        var settings = new SettingsViewModel();

        Assert.Equal(["V2"], settings.ThemeNames);
        Assert.Equal(AppTheme.Design, settings.ActiveTheme);
    }

    [Theory]
    [InlineData("default")]
    [InlineData("unknown")]
    [InlineData("v1")] // V1 is hidden: whoever saved it gets V2.
    public void AnOldOrUnknownThemeIdGivesV2(string id) => Assert.Equal(AppTheme.Design, AppTheme.Resolve(id, allowRestricted: false));
}
