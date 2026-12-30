using UsbHelper.Core.Diagnostics;

namespace UsbHelper.Core.Tests.Diagnostics;

public class PersonalDataTests
{
    [Fact]
    public void ALogLosesEveryCompanyAndEmailItEverNamed()
    {
        var log = "Company: Acme AB\nLicensed to: a.b@example.com\nSetting changed: Company name, Newco\nExported for Acme AB by c@example.org\nCompany: none";

        var clean = PersonalData.Log(log, ["Room 9", null]);

        Assert.DoesNotContain("Acme", clean, StringComparison.Ordinal);
        Assert.DoesNotContain("Newco", clean, StringComparison.Ordinal);
        Assert.DoesNotContain("@", clean, StringComparison.Ordinal);
        Assert.Contains("Company: none", clean, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Anna – iPhone-mikrofon", "iPhone-mikrofon")]
    [InlineData("Anna Berg's AirPods Pro", "AirPods Pro")]
    [InlineData("iPhone de Anna", "iPhone")]
    [InlineData(@"Anna\u0027s iPad", "iPad")]
    [InlineData("iPhone19,2", "iPhone19,2")]
    public void AnAppleNameLosesThePerson(string name, string expected) =>
        Assert.Equal(expected, PersonalData.AppleNames(name, new Dictionary<string, int>()));

    [Fact]
    public void TwoPhonesAreNumberedAndKeepTheirNumber()
    {
        var clean = PersonalData.AppleNames("Anna – iPhone-kamera, Bo – iPhone-kamera, Anna – iPhone-mikrofon", new Dictionary<string, int>());

        Assert.Equal("iPhone-kamera, iPhone 2-kamera, iPhone-mikrofon", clean);
    }

    [Theory]
    [InlineData("Anna’s Headset", "Headset")]
    [InlineData("MacBook Pro", "MacBook Pro")]
    public void ADeviceNameLosesThePerson(string name, string expected) => Assert.Equal(expected, PersonalData.DeviceName(name));
}
