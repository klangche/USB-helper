using System.Text.RegularExpressions;
using UsbHelper.Core.Database;

namespace UsbHelper.Core.Tests.Database;

/// <summary>
/// The manufacturer's template (#376), <c>guides/.template.yaml</c> on the database branch: it loads as is, every example
/// in it loads when uncommented, and a philosophy with a mistake gives the error with its line.
/// </summary>
public class PhilosophyTemplateTests
{
    private static string Template() => File.ReadAllText(Path.Combine(RealDatabaseV4Tests.Folder(), "guides", ".template.yaml"));

    private static HardwareDatabase Database() =>
        HardwareDatabase.LoadV4(Directory.EnumerateFiles(RealDatabaseV4Tests.Folder(), "*.yaml", SearchOption.AllDirectories)
            .ToDictionary(path => Path.GetRelativePath(RealDatabaseV4Tests.Folder(), path).Replace('\\', '/'), File.ReadAllText));

    // The template's file name, dated with its sign-off, as the guide tells a manufacturer to name it.
    private static string FileName(string yaml) => $"template-{Regex.Match(yaml, @"^  date: (\S+)", RegexOptions.Multiline).Groups[1].Value}.yaml";

    private static IReadOnlyList<DatabaseError> Errors(string yaml)
    {
        try
        {
            PhilosophyDraft.LoadFile(Database(), FileName(yaml), yaml);
            return [];
        }
        catch (DatabaseException e)
        {
            return e.Errors;
        }
    }

    /// <summary>
    /// The template with example <paramref name="example"/> used: the '# ' in front of each line after its
    /// '# Example N:' marker removed, at the marker's indentation. A top-level line it uncomments replaces the live line
    /// with the same key, as the template says ("replace the line above").
    /// </summary>
    public static string Uncomment(string template, int example)
    {
        var lines = template.Split('\n').ToList();
        for (var i = 0; i < lines.Count; i++)
        {
            if (Regex.Match(lines[i], @"^(\s*)# Example (\d+):") is not { Success: true } marker || int.Parse(marker.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture) != example)
            {
                continue;
            }
            var indent = marker.Groups[1].Value;
            for (var j = i + 1; j < lines.Count && lines[j].StartsWith(indent + "# ", StringComparison.Ordinal) && !Regex.IsMatch(lines[j], @"^\s*# Example \d+:"); j++)
            {
                lines[j] = indent + lines[j][(indent.Length + 2)..];
                var key = lines[j].Split('#')[0].TrimEnd();
                if (indent.Length == 0 && !key.EndsWith(':') && key.Split(':')[0] is { Length: > 0 } name && !char.IsWhiteSpace(name[0])
                    && lines.FindIndex(line => line.StartsWith(name + ":", StringComparison.Ordinal)) is var live && live >= 0 && live != j)
                {
                    lines[live] = "";
                }
            }
        }
        return string.Join('\n', lines);
    }

    private static IEnumerable<int> ExampleNumbers() => Regex.Matches(Template(), @"^\s*# Example (\d+):", RegexOptions.Multiline)
        .Select(match => int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)).Distinct().Order();

    public static TheoryData<int> Examples() => [.. ExampleNumbers()];

    [Fact]
    public void TheTemplateLoadsAsIs()
    {
        var template = Template();
        Assert.Empty(Errors(template).Select(error => error.ToString()));
        var guide = PhilosophyDraft.LoadFile(Database(), FileName(template), template);
        Assert.False(guide.Selectable);
        Assert.Null(guide.Root.Find("requires"));
        Assert.DoesNotContain("\nmst:", template, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Examples))]
    public void EachExampleLoadsWhenUncommented(int example)
    {
        var template = Template();
        var used = Uncomment(template, example);
        Assert.NotEqual(template, used);
        Assert.Empty(Errors(used).Select(error => error.ToString()));
    }

    [Fact]
    public void AllExamplesLoadTogether() =>
        Assert.Empty(Errors(ExampleNumbers().Aggregate(Template(), Uncomment)).Select(error => error.ToString()));

    // A test philosophy with a mistake gives the error with its line.
    [Theory]
    [InlineData("  tiers:  # what 'tiers' may reach", "  lanes:  # what 'lanes' may reach", "lanes")]
    [InlineData("    quote: Replace this with the exact words for this limit.  # its words, copied exactly", "", "quote")]
    [InlineData("selectable: false", "selectable: false\nmst: 1", "mst")]
    public void AMistakeGivesItsErrorWithItsLine(string line, string replacement, string named)
    {
        var template = Template();
        Assert.Contains(line, template, StringComparison.Ordinal);
        var errors = Errors(template.Replace(line, replacement, StringComparison.Ordinal));
        Assert.Contains(errors, error => error.Line > 0 && error.Message.Contains(named, StringComparison.Ordinal));
    }
}
