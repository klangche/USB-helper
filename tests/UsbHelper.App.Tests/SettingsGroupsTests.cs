using System.Xml.Linq;

namespace UsbHelper.App.Tests;

/// <summary>Every group on the Settings page has a title, and the tab adds no settings of its own beside the popup's (#1201).</summary>
public sealed class SettingsGroupsTests
{
    [Fact]
    public void TheGroupsAreTitledInOrder()
    {
        var titles = Xaml("SettingsWindow.axaml").Descendants()
            .Where(element => element.Name.LocalName == "TextBlock" && (string?)element.Attribute("Classes") == "group")
            .Select(element => (string?)element.Attribute("Text"));
        Assert.Equal(
            new[] { "SettingsUpdates", "SettingsAppearance", "SettingsStartAndClose", "SettingsLockedTitle", "SettingsTools" }
                .Select(key => $"{{x:Static res:Strings.{key}}}"),
            titles);
    }

    [Fact]
    public void TheTabHasNoUpdateOrLicenseControlsOfItsOwn()
    {
        var text = Xaml("DesignShell.axaml").ToString();
        // Pro is got in Settings only; the locked Export item is one plain item that says "Pro", with no button of its own.
        var pro = Assert.Single(Xaml("DesignShell.axaml").Descendants(), element => (string?)element.Attribute("Text") == "{x:Static res:Strings.ProBadge}");
        Assert.Equal("TextBlock", pro.Name.LocalName);
        Assert.DoesNotContain("MenuCheckForUpdates", text, StringComparison.Ordinal);
    }

    private static XElement Xaml(string file)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "src", "UsbHelper.App", file);
            if (File.Exists(candidate))
            {
                return XElement.Load(candidate);
            }
        }
        throw new FileNotFoundException(file);
    }
}
