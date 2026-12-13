using UsbHelper.App.Licensing;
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
    public void ALockedSettingsModelOffersNoSwitch()
    {
        var settings = new SettingsViewModel { NewDesign = true };

        Assert.False(settings.NewDesignAvailable);
        Assert.False(settings.NewDesignOn);
    }
}
