using System.Xml.Linq;

namespace UsbHelper.App.Tests;

/// <summary>Dialogs open inside the main window (#632): a window of their own made the app lag while the strip runs.</summary>
public class InAppDialogTests
{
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

    [Theory]
    [InlineData("UpdateWindow.axaml")]
    [InlineData("AboutWindow.axaml")]
    [InlineData("ProfileWindow.axaml")]
    [InlineData("RefreshWindow.axaml")]
    [InlineData("SessionWindow.axaml")]
    [InlineData("ExportWindow.axaml")]
    public void TheDialogIsDrawnInsideTheMainWindow(string file) => Assert.Equal("InAppDialog", Xaml(file).Name.LocalName);

    // A click beside the export popup or the visual overview closes it, like its close button.
    [Theory]
    [InlineData("ExportWindow.axaml")]
    [InlineData("OverviewWindow.axaml")]
    public void AClickOutsideClosesTheDialog(string file) => Assert.Equal("True", (string?)Xaml(file).Attribute("ClosesOnClickOutside"));
}
