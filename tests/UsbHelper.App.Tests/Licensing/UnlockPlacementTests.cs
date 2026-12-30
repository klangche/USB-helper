using System.Xml.Linq;

namespace UsbHelper.App.Tests.Licensing;

/// <summary>
/// Where the unlock popup opens (#238): the top bar while locked, the status line while unlocked, and the locked branding in
/// Settings, which keeps no code fields.
/// </summary>
public sealed class UnlockPlacementTests
{
    private static readonly XNamespace Avalonia = "https://github.com/avaloniaui";
    private static readonly XName Name = XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml");

    private static XElement Named(XElement root, string name) => root.Descendants().Single(element => (string?)element.Attribute(Name) == name);

    [Fact]
    public void TheTopBarHasNoUnlockButtonBecauseUnlockIsInTheSettings()
    {
        var window = Xaml("MainWindow.axaml");
        var branding = Named(window, "Branding");
        var topBar = branding.Parent!;
        // The branding is unchanged (#229): the last child of the top bar, in what is left of it.
        Assert.Null(branding.ElementsAfterSelf().FirstOrDefault());
        Assert.Equal("Right", (string?)branding.Attribute("HorizontalAlignment"));

        // Unlock is in the settings: the top bar has no unlock item, locked or unlocked.
        Assert.DoesNotContain(topBar.Descendants(Avalonia + "Button"), element => (string?)element.Attribute("Content") == "{x:Static res:Strings.UnlockOpen}");
        Assert.Empty(topBar.Descendants(Avalonia + "HyperlinkButton"));
        Assert.DoesNotContain("Unlock.UnlockedText", topBar.ToString(), StringComparison.Ordinal);
        Assert.Single(topBar.Descendants(), element => element.Name.LocalName == "HideWhenNarrow"); // the company name's
    }

    [Fact]
    public void TheStatusLineAtTheBottomAlwaysShowsWhoItIsUnlockedTo()
    {
        var window = Xaml("MainWindow.axaml");
        var status = Named(window, "UnlockStatus");
        // A direct part of the window's layout, docked at the bottom before the main area, so it never gives way.
        Assert.Equal("DockPanel", status.Parent!.Name.LocalName);
        // The layout sits under the in-app dialog layer's panel (#634).
        Assert.Same(Named(window, "DesignSwitch").Element(Avalonia + "DockPanel"), status.Parent);
        Assert.Equal("Bottom", (string?)status.Attribute("DockPanel.Dock"));
        Assert.Equal("Grid", status.Parent.Elements().Last().Name.LocalName);
        Assert.Null(status.Attribute("IsVisible")); // the footer line always shows, for the database marker

        var link = status.Descendants(Avalonia + "HyperlinkButton").Single();
        Assert.Equal("{Binding Unlock.FeaturesUnlocked}", (string?)link.Attribute("IsVisible"));
        Assert.Equal("{Binding Unlock.UnlockedText}", (string?)link.Attribute("Content"));
        Assert.Equal("{Binding UnlockCommand}", (string?)link.Attribute("Command"));
        Assert.DoesNotContain("TextTrimming", status.ToString(), StringComparison.Ordinal);

        // The database marker shares the footer, on the right, below the line.
        var marker = Named(window, "DatabaseMarker");
        Assert.Contains(marker, status.Descendants());
        Assert.Equal("Right", (string?)marker.Attribute("DockPanel.Dock"));
    }

    [Fact]
    public void SettingsHasNoCodeFieldsAndItsLockedTextOpensThePopup()
    {
        var settings = Xaml("SettingsWindow.axaml");
        var text = settings.ToString();
        Assert.DoesNotContain("Strings.UnlockEmail", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Strings.UnlockCode", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Strings.SupportTitle", text, StringComparison.Ordinal);

        // One locked-features text, which says it also unlocks PDF reports, and the one licence button (Unlock or License), always there.
        // The only link is the one to make a GitHub account.
        Assert.Equal("{Binding CreateAccountCommand}", (string?)Assert.Single(settings.Descendants(Avalonia + "HyperlinkButton")).Attribute("Command"));
        var locked = Named(settings, "LockedFeatures");
        Assert.Equal("{Binding !BrandingUnlocked}", (string?)locked.Attribute("IsVisible"));
        var button = Assert.Single(settings.Descendants(Avalonia + "Button"), element => (string?)element.Attribute("Click") == "OpenUnlock");
        Assert.Equal("LicenceButton", (string?)button.Attribute(Name));
        Assert.Null(button.Attribute("IsVisible"));
        // Pro is got here: the Store's window or GitHub sign-in.
        var pro = Named(settings, "ProPanel");
        Assert.Contains(pro.Descendants(Avalonia + "Button"), element => (string?)element.Attribute("Command") == "{Binding GetStoreProCommand}");
        Assert.Contains(pro.Descendants(Avalonia + "Button"), element => (string?)element.Attribute("Command") == "{Binding SignInCommand}");
        Assert.Contains("PDF reports", Resources.Strings.SettingsLockedText, StringComparison.Ordinal);
    }

    [Fact]
    public void ThePopupHasEmailCodeUnlockCancelAndRemoveCode()
    {
        var popup = Xaml("UnlockWindow.axaml");
        var buttons = popup.Descendants(Avalonia + "Button").ToDictionary(element => (string)element.Attribute("Content")!);
        Assert.Equal("{Binding UnlockCommand}", (string?)buttons["{x:Static res:Strings.UnlockButton}"].Attribute("Command"));
        Assert.Equal("True", (string?)buttons["{x:Static res:Strings.UnlockCancel}"].Attribute("IsCancel"));
        Assert.Equal("{Binding RemoveCommand}", (string?)buttons["{x:Static res:Strings.UnlockRemove}"].Attribute("Command"));
        Assert.Equal("{Binding IsUnlocked}", (string?)buttons["{x:Static res:Strings.UnlockRemove}"].Attribute("IsVisible"));
        var boxes = popup.Descendants(Avalonia + "TextBox").Select(element => (string?)element.Attribute("Text")).ToList();
        Assert.Equal(["{Binding Email}", "{Binding Code}"], boxes);
    }

    // #636: Settings, the unlock popup and the logo crop open inside the main window; Settings and the crop scroll when the window is low.
    [Theory]
    [InlineData("SettingsWindow.axaml")]
    [InlineData("UnlockWindow.axaml")]
    [InlineData("LogoCropWindow.axaml")]
    public void TheDialogIsDrawnInsideTheMainWindow(string file)
    {
        var dialog = Xaml(file);
        Assert.Equal("InAppDialog", dialog.Name.LocalName);
        Assert.Equal(file != "UnlockWindow.axaml" ? "True" : null, (string?)dialog.Attribute("Scrolls"));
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
