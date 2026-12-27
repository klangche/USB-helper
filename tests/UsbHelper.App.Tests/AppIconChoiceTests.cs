using SkiaSharp;
using UsbHelper.App.Settings;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.Diagnostics;

namespace UsbHelper.App.Tests;

/// <summary>The built-in icon picker, and the SVG safety of the pictures the app does import (the company logo).</summary>
public sealed class AppIconChoiceTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("usbhelper-icon-").FullName;

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private SettingsViewModel Load() => SettingsViewModel.Load(new SettingsFile(Path.Combine(folder, "settings.json")), new EventLog());

    private CompanyLogo Logo() => new(Path.Combine(folder, "branding"));

    private string Write(string name, string text)
    {
        var path = Path.Combine(folder, name);
        File.WriteAllText(path, text);
        return path;
    }

    private const string Red = """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 200 100"><rect width="200" height="100" fill="#ff0000"/></svg>""";

    private static readonly BuiltInIcon[] Two = [.. BuiltInIcon.All, new("Second", "Second", "usb-helper.ico", null)];

    [Fact]
    public void WithOneIconTheSettingIsHidden()
    {
        var settings = Load();

        Assert.False(settings.IconsOffered);
        Assert.Equal("Standard", settings.AppIcon.Id);
    }

    [Fact]
    public void WithTwoIconsTheChoiceIsKeptAndAnIconThatNoLongerShipsFallsBackToTheFirst()
    {
        var file = new SettingsFile(Path.Combine(folder, "settings.json"));
        var settings = new SettingsViewModel { Icons = Two };
        Assert.True(settings.IconsOffered);
        settings.IconIndex = 1;
        Assert.Equal("Second", settings.AppIcon.Id);

        file.Save(new AppSettings { AppIcon = "Second" });

        Assert.Equal("Standard", Load().AppIcon.Id);
    }

    [Theory]
    [InlineData("broken.png", "not a picture")]
    [InlineData("page.svg", "<html/>")]
    [InlineData("link.gif", "GIF89a")]
    public void ALogoThatCannotBeReadIsRefused(string name, string content) =>
        Assert.Throws<InvalidDataException>(() => Logo().Import(Write(name, content)));

    [Fact]
    public void DeeplyNestedGroupsAreRefusedAndDoNotCrash()
    {
        var deep = string.Concat(Enumerable.Repeat("<g>", 400)) + "<rect width='9' height='9'/>" + string.Concat(Enumerable.Repeat("</g>", 400));

        Assert.Throws<InvalidDataException>(() => Logo().Import(Write("deep.svg", $"<svg xmlns='http://www.w3.org/2000/svg' width='9' height='9'>{deep}</svg>")));
    }

    [Fact]
    public void AnSvgLogoDrawsNoOtherFile()
    {
        var other = new Uri(Write("secret.svg", Red)).AbsoluteUri;
        var logo = Logo();

        logo.Import(Write("spy.svg", $"""
            <svg xmlns="http://www.w3.org/2000/svg" width="300" height="100">
              <rect width="10" height="10" fill="#00ff00"/>
              <image href="{other}" x="100" width="100" height="100"/>
            </svg>
            """));

        using var stored = SKBitmap.Decode(logo.Png(128));
        Assert.Equal(0, stored.GetPixel(stored.Width / 2, stored.Height / 2).Alpha);
    }

    [Fact]
    public void TheStoreAppPromisesNoTaskbarChange()
    {
        var settings = new SettingsViewModel { AppUpdates = false };

        Assert.Contains("may keep the standard icon", settings.IconNote);
    }
}
