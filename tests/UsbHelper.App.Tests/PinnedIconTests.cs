using UsbHelper.App.Update;

namespace UsbHelper.App.Tests;

public class PinnedIconTests
{
    [Fact]
    public void RefreshesOncePerVersion()
    {
        var folder = Directory.CreateTempSubdirectory().FullName;
        var marker = Path.Combine(folder, "USB-helper", "icon-version.txt");
        var refreshed = 0;
        foreach (var version in new[] { "1.0.0", "1.0.0", "1.1.0" })
        {
            PinnedIcon.RefreshOnce(marker, version, () => refreshed++);
        }
        Assert.Equal(2, refreshed);
        Directory.Delete(folder, true);
    }
}
