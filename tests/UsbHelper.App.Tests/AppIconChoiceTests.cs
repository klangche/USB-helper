using SkiaSharp;
using UsbHelper.App.Settings;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.Diagnostics;

namespace UsbHelper.App.Tests;

/// <summary>The app icon the user picks in Settings: standard, text or their own picture.</summary>
public sealed class AppIconChoiceTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("usbhelper-icon-").FullName;

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private SettingsViewModel Load() => SettingsViewModel.Load(new SettingsFile(Path.Combine(folder, "settings.json")), new EventLog());

    private string Write(string name, string text)
    {
        var path = Path.Combine(folder, name);
        File.WriteAllText(path, text);
        return path;
    }

    private const string Wide = """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 200 100"><rect width="200" height="100" fill="#ff0000"/></svg>""";

    [Fact]
    public void TheStandardIconIsTheDefaultAndTheTextChoiceIsKept()
    {
        var settings = Load();
        Assert.Equal("Standard", settings.AppIcon);

        settings.ChooseIcon("Text");

        Assert.True(Load().IsTextIcon);
    }

    [Fact]
    public void AnOwnPictureIsStoredSquareAndWholeAndRemovingItGoesBackToStandard()
    {
        var settings = Load();

        settings.ImportIcon(Write("wide.svg", Wide));

        Assert.True(Load().IsOwnIcon);
        using (var stored = SKBitmap.Decode(settings.OwnIconPreview))
        {
            Assert.Equal((512, 512), (stored.Width, stored.Height));
            Assert.Equal(255, stored.GetPixel(256, 256).Red);
            Assert.Equal(0, stored.GetPixel(256, 10).Alpha); // Centred, not stretched.
        }

        settings.RemoveIcon();

        Assert.Equal("Standard", Load().AppIcon);
        Assert.False(settings.HasOwnIcon);
    }

    [Theory]
    [InlineData("broken.png", "not a picture")]
    [InlineData("photo.gif", "GIF89a")]
    [InlineData("page.svg", "<html/>")]
    public void ARefusedPictureChangesNothingAndSaysWhy(string name, string content)
    {
        var settings = Load();
        settings.ChooseIcon("Text");

        settings.ImportIcon(Write(name, content));

        Assert.Equal("Text", settings.AppIcon);
        Assert.False(settings.HasOwnIcon);
        Assert.Contains("icon was not changed", settings.IconMessage);
    }

    [Fact]
    public void DeeplyNestedGroupsAreRefusedAndDoNotCrash()
    {
        var settings = Load();
        var deep = string.Concat(Enumerable.Repeat("<g>", 400)) + "<rect width='9' height='9'/>" + string.Concat(Enumerable.Repeat("</g>", 400));

        settings.ImportIcon(Write("deep.svg", $"<svg xmlns='http://www.w3.org/2000/svg' width='9' height='9'>{deep}</svg>"));

        Assert.False(settings.HasOwnIcon);
        Assert.NotNull(settings.IconMessage);
    }

    [Fact]
    public void AnSvgDrawsNoOtherFile()
    {
        var other = new Uri(Write("secret.svg", Wide)).AbsoluteUri;
        var settings = Load();

        settings.ImportIcon(Write("spy.svg", $"""
            <svg xmlns="http://www.w3.org/2000/svg" width="100" height="100">
              <rect width="10" height="10" fill="#00ff00"/>
              <image href="{other}" y="20" width="100" height="50"/>
            </svg>
            """));

        using var stored = SKBitmap.Decode(settings.OwnIconPreview);
        Assert.Equal(0, stored.GetPixel(256, 230).Alpha);
    }

    [Fact]
    public void AFileOverTenMegabytesIsRefused()
    {
        var settings = Load();

        settings.ImportIcon(Write("big.svg", Wide + new string(' ', (int)OwnIcon.MaxBytes)));

        Assert.False(settings.HasOwnIcon);
        Assert.NotNull(settings.IconMessage);
    }

    [Fact]
    public void AMissingOwnPictureFallsBackToTheStandardIcon()
    {
        var settings = Load();
        settings.ImportIcon(Write("own.svg", Wide));

        File.Delete(settings.OwnIcon!.Path);

        Assert.True(settings.IsStandardIcon);
    }

    [Fact]
    public void TheStoreAppPromisesNoTaskbarChange()
    {
        var settings = new SettingsViewModel { AppUpdates = false };

        Assert.Contains("may keep the standard icon", settings.IconNote);
    }
}
