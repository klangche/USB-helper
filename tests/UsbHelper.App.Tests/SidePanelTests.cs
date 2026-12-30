using System.Xml.Linq;

namespace UsbHelper.App.Tests;

/// <summary>The side panel's problems keep their heading (#265, #1477).</summary>
public sealed class SidePanelTests
{
    private static readonly XNamespace Avalonia = "https://github.com/avaloniaui";

    [Fact]
    public void TheProblemsHaveTheirHeadingRightAboveThem()
    {
        var items = Xaml("ResultsArea.axaml").Descendants(Avalonia + "ItemsControl").Single(element => (string?)element.Attribute("ItemsSource") == "{Binding Problems}");

        // The heading's row holds Clear all beside it.
        var text = Assert.Single(items.ElementsBeforeSelf().Last().DescendantsAndSelf(Avalonia + "TextBlock"));
        Assert.Equal("{x:Static res:Strings.SectionProblems}", (string?)text.Attribute("Text"));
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
