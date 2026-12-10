using System.Xml.Linq;

namespace UsbHelper.App.Tests;

/// <summary>The large windows open inside the main window (#637): a window of their own made the app lag while the strip runs.</summary>
public class LargeDialogTests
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
    [InlineData("LogWindow.axaml")]
    [InlineData("PdfViewerWindow.axaml")]
    [InlineData("CustomGuideWindow.axaml")]
    [InlineData("PhilosophyWizardWindow.axaml")]
    [InlineData("OverviewWindow.axaml")]
    public void TheWindowIsDrawnInsideTheMainWindow(string file) => Assert.Equal("InAppDialog", Xaml(file).Name.LocalName);
}
