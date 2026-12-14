using UsbHelper.App.Licensing;

namespace UsbHelper.App.Tests;

public class LicenceNameTests
{
    [Theory]
    [InlineData("linus.klang@example.com", "Linus Klang")]
    [InlineData("klangche@example.com", "Klangche")]
    [InlineData("anna-lisa_berg@example.com", "Anna Lisa Berg")]
    [InlineData("a..b@example.com", "A B")]
    [InlineData("@example.com", "@example.com")]
    [InlineData("plain", "Plain")]
    public void TheNameIsTheEmailsLocalPartAsWords(string email, string name) => Assert.Equal(name, LicenceName.From(email));
}
