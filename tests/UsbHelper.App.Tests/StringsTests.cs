using System.Xml.Linq;

namespace UsbHelper.App.Tests;

public class StringsTests
{
    // The build keeps only the first of two entries with one name (#1181: the report window showed the PDF's title).
    [Fact]
    public void EveryStringNameIsUsedOnce()
    {
        var path = Path.Combine(RepositoryRoot(), "src", "UsbHelper.App", "Resources", "Strings.resx");
        var repeated = XDocument.Load(path).Root!.Elements("data")
            .GroupBy(data => (string)data.Attribute("name")!).Where(group => group.Count() > 1).Select(group => group.Key);

        Assert.Empty(repeated);
    }

    private static string RepositoryRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder != null && !File.Exists(Path.Combine(folder.FullName, "UsbHelper.slnx")))
        {
            folder = folder.Parent;
        }
        return folder?.FullName ?? throw new InvalidOperationException("UsbHelper.slnx not found");
    }
}
