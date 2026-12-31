using System.Xml.Linq;

namespace UsbHelper.App.Tests;

/// <summary>The data file is called a setup file: the file format's name is never shown to people (owner 2026-12-31).</summary>
public sealed class NoJsonInTextsTests
{
    [Fact]
    public void NoTextOfTheAppSaysJson()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory!.FullName, "UsbHelper.slnx")))
        {
            directory = directory.Parent;
        }
        var texts = XDocument.Load(Path.Combine(directory.FullName, "src", "UsbHelper.App", "Resources", "Strings.resx")).Root!.Elements("data");

        Assert.Empty(texts.Where(text => text.Element("value")!.Value.Contains("json", StringComparison.OrdinalIgnoreCase))
            .Select(text => (string)text.Attribute("name")!));
    }
}
