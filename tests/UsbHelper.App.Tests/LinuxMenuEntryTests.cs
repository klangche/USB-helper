using UsbHelper.App.Update;

namespace UsbHelper.App.Tests;

public sealed class LinuxMenuEntryTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory().FullName;

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private string Entry => Path.Combine(folder, "data", "applications", "usb-helper.desktop");

    private bool Write(string appImage)
    {
        var icon = Path.Combine(folder, "icon.svg");
        File.WriteAllText(icon, "<svg/>");
        return LinuxMenuEntry.Write(appImage, icon, Path.Combine(folder, "data"));
    }

    [Fact]
    public void ADownloadedAppImageGetsAnEntryAndIconThatFollowItWhenMoved()
    {
        Assert.True(Write("/home/a/Downloads/USB-helper.AppImage"));
        Assert.True(Write("/home/a/Apps/USB-helper.AppImage"));

        Assert.Contains("Exec=\"/home/a/Apps/USB-helper.AppImage\"\n", File.ReadAllText(Entry));
        Assert.Contains("TryExec=/home/a/Apps/USB-helper.AppImage\n", File.ReadAllText(Entry));
        Assert.True(File.Exists(Path.Combine(folder, "data", "icons", "hicolor", "scalable", "apps", "usb-helper.svg")));
    }

    [Fact]
    public void AnEntryTheAppDidNotWriteStays()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Entry)!);
        File.WriteAllText(Entry, "Exec=mine\n");

        Assert.False(Write("/home/a/USB-helper.AppImage"));

        Assert.Equal("Exec=mine\n", File.ReadAllText(Entry));
    }

    [Fact]
    public void AnIconTheAppDidNotWriteStays()
    {
        var icon = Path.Combine(folder, "data", "icons", "hicolor", "scalable", "apps", "usb-helper.svg");
        Directory.CreateDirectory(Path.GetDirectoryName(icon)!);
        File.WriteAllText(icon, "mine");

        Assert.True(Write("/home/a/USB-helper.AppImage"));

        Assert.Equal("mine", File.ReadAllText(icon));
    }

    [Fact]
    public void ReservedCharactersInThePathAreEscaped() =>
        Assert.Contains("Exec=\"/a b/100%%/\\\\$x\"\n", LinuxMenuEntry.Text("/a b/100%/$x"));
}
