using System.Text.Json;

namespace UsbHelper.App.Tests;

public class ThirdPartyNoticesTests
{
    [Fact]
    public void EveryShippedPackageIsListedWithItsVersion()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root!.FullName, "UsbHelper.slnx")))
        {
            root = root.Parent;
        }
        var notices = File.ReadAllText(Path.Combine(root.FullName, "THIRD-PARTY-NOTICES.txt"));
        var missing = new SortedSet<string>();
        foreach (var file in Directory.EnumerateDirectories(Path.Combine(root.FullName, "src"))
            .Where(folder => !folder.EndsWith("UsbHelper.Cli", StringComparison.Ordinal))
            .Select(folder => Path.Combine(folder, "packages.lock.json")))
        {
            using var json = JsonDocument.Parse(File.ReadAllText(file));
            foreach (var package in json.RootElement.GetProperty("dependencies").EnumerateObject().SelectMany(target => target.Value.EnumerateObject()))
            {
                if (package.Value.GetProperty("type").GetString() != "Project"
                    && $"{package.Name} {package.Value.GetProperty("resolved").GetString()}:" is var line && !notices.Contains(line, StringComparison.Ordinal))
                {
                    missing.Add(line);
                }
            }
        }
        Assert.Empty(missing);
    }
}
