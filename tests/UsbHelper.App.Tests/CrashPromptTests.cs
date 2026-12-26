using System.Xml.Linq;

namespace UsbHelper.App.Tests;

/// <summary>The offer to report a crash can never be turned off (owner 2026-12-26).</summary>
public class CrashPromptTests
{
    private static string AppSource(string file)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "src", "UsbHelper.App", file);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }
        throw new FileNotFoundException(file);
    }

    [Fact]
    public void ThePopupOnlyOffersReportAndNotNow()
    {
        var clicks = XElement.Load(AppSource("CrashPromptWindow.axaml")).Descendants()
            .Where(element => element.Name.LocalName == "Button")
            .Select(button => (string?)button.Attribute("Click"));

        Assert.Equal(["ReportClick", "NotNowClick"], clicks);
    }

    // With no setting left, someone who once chose "Never ask again" is asked after the next crash.
    [Fact]
    public void NoSettingTurnsTheOfferOff() => Assert.Null(typeof(global::UsbHelper.App.Settings.AppSettings).GetProperty("OfferCrashReport"));
}
