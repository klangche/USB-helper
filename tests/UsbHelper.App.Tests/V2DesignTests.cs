using System.Globalization;
using System.Text.RegularExpressions;

namespace UsbHelper.App.Tests;

/// <summary>The locked V2 rules in design/THEME.md: the new design's files keep to the listed values, or to a listed exception.</summary>
public partial class V2DesignTests
{
    private static readonly string[] Files = ["V2Theme.axaml", "V2Motion.axaml", "DesignShell.axaml"];

    private static string Root([System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));

    private static string Guide => File.ReadAllText(Path.Combine(Root(), "design", "THEME.md"));

    private static string Source(string file) => Comments().Replace(File.ReadAllText(Path.Combine(Root(), "src", "UsbHelper.App", file)), "");

    private static bool Excepted(string file, string value) => Guide.Contains($"| `{file}` | `{value}` |", StringComparison.Ordinal);

    private static double[] Allowed(string name)
    {
        var row = Regex.Match(Guide, $@"\| {name} \| ([0-9., ]+) \|");
        Assert.True(row.Success, $"design/THEME.md has no row for {name}.");
        return [.. row.Groups[1].Value.Split(", ").Select(each => double.Parse(each, CultureInfo.InvariantCulture))];
    }

    [Theory]
    [InlineData("Corner radius", @"CornerRadius(?:=""|"" Value=""|Radius"">)([0-9.]+)")]
    [InlineData("Font size", @"FontSize(?:=""|"" Value=""|FontSize"">)([0-9.]+)")]
    [InlineData("Duration in seconds", @"Duration=""0:0:([0-9.]+)")]
    public void TheDesignUsesOnlyTheListedValues(string name, string pattern)
    {
        var allowed = Allowed(name);
        var wrong = Files.SelectMany(file => Regex.Matches(Source(file), pattern)
                .Select(match => match.Groups[1].Value)
                .Where(value => !allowed.Contains(double.Parse(value, CultureInfo.InvariantCulture)) && !Excepted(file, value))
                .Select(value => $"{file}: {value}"))
            .ToList();
        Assert.Empty(wrong);
    }

    [Fact]
    public void TheShellTakesItsColoursFromTheTheme()
    {
        var wrong = Colours().Matches(Source("DesignShell.axaml")).Select(match => match.Value).Where(value => !Excepted("DesignShell.axaml", value)).ToList();
        Assert.Empty(wrong);
    }

    [GeneratedRegex("<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex Comments();

    [GeneratedRegex("#[0-9A-Fa-f]{6,8}")]
    private static partial Regex Colours();
}
