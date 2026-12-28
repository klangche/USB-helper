using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace UsbHelper.App.Tests;

/// <summary>
/// The new design reaches everything (owner 2026-12-22): every window, dialog, popup, drop-down and page is looked at when it is added.
/// design/theme-coverage.json lists every XAML file of the app with what it is and how many popups it has. A new file, or a new popup
/// or drop-down in a file, fails these tests until someone has opened it in the new design and updated the list. See design/THEME.md.
/// </summary>
public partial class ThemeCoverageTests
{
    private const string Help = " See design/THEME.md: check it in the new design (light and dark), then update design/theme-coverage.json.";

    private static string Root()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "design", "theme-coverage.json")))
            {
                return directory.FullName;
            }
        }
        throw new FileNotFoundException("design/theme-coverage.json");
    }

    private static JsonElement Coverage() => JsonDocument.Parse(File.ReadAllText(Path.Combine(Root(), "design", "theme-coverage.json"))).RootElement;

    private static IEnumerable<string> Files(string pattern) => Directory
        .EnumerateFiles(Path.Combine(Root(), "src", "UsbHelper.App"), pattern, SearchOption.AllDirectories)
        .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
            && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
        .Select(file => Path.GetRelativePath(Path.Combine(Root(), "src", "UsbHelper.App"), file).Replace('\\', '/'))
        .Order(StringComparer.Ordinal);

    [GeneratedRegex("<(Flyout|MenuFlyout|ContextMenu|ComboBox|DropDownButton|Popup|SplitButton)[ >/]")]
    private static partial Regex PopupTag();

    [GeneratedRegex(@"new (Flyout|MenuFlyout|ContextMenu|Popup|ComboBox)\b")]
    private static partial Regex PopupCode();

    [Fact]
    public void EveryXamlFileIsInTheThemeCoverageList()
    {
        var listed = Coverage().EnumerateObject().Select(each => each.Name).Where(name => name != "_code").ToHashSet();
        foreach (var file in Files("*.axaml"))
        {
            Assert.True(listed.Contains(file), $"{file} is not in design/theme-coverage.json." + Help);
        }
        foreach (var name in listed)
        {
            Assert.True(File.Exists(Path.Combine(Root(), "src", "UsbHelper.App", name)), $"design/theme-coverage.json lists {name}, which does not exist.");
        }
    }

    [Fact]
    public void EveryPopupAndDropDownIsCounted()
    {
        var coverage = Coverage();
        foreach (var file in Files("*.axaml"))
        {
            var counted = coverage.GetProperty(file).GetProperty("popups").GetInt32();
            var found = PopupTag().Matches(File.ReadAllText(Path.Combine(Root(), "src", "UsbHelper.App", file))).Count;
            Assert.True(counted == found, $"{file} has {found} popups or drop-downs, the list says {counted}." + Help);
        }
        var code = coverage.GetProperty("_code");
        foreach (var file in Files("*.cs"))
        {
            var found = PopupCode().Matches(File.ReadAllText(Path.Combine(Root(), "src", "UsbHelper.App", file))).Count;
            var counted = code.TryGetProperty(file, out var each) ? each.GetInt32() : 0;
            Assert.True(counted == found, $"{file} makes {found} popups or drop-downs in code, the list says {counted}." + Help);
        }
    }

    // Counting the drop-downs did not show that they had Fluent's plain black boxes (#1266): every kind of field the app uses
    // must also have a style of its own in the new design.
    [Fact]
    public void EveryKindOfFieldHasAV2Style()
    {
        string[] fields = ["TextBox", "ComboBox", "NumericUpDown", "TimePicker", "DatePicker", "CalendarDatePicker", "AutoCompleteBox", "DropDownButton", "SplitButton"];
        var app = Path.Combine(Root(), "src", "UsbHelper.App");
        var theme = File.ReadAllText(Path.Combine(app, "V2Theme.axaml"));
        var sources = Files("*.axaml").Concat(Files("*.cs")).Select(file => File.ReadAllText(Path.Combine(app, file))).ToList();
        foreach (var field in fields.Where(field => sources.Any(text => Regex.IsMatch(text, $@"<{field}[\s/>]|new {field}\b"))))
        {
            Assert.True(Regex.IsMatch(theme, $@"Selector=""(?:[^""]*, )?{field}\b"), $"{field} is used but V2Theme.axaml has no style for it." + Help);
        }
    }

    // A window of its own opens behind the main window or lags the app (#632). Everything that opens is a dialog on the dialog layer,
    // which carries the new design's styles.
    [Fact]
    public void NothingOpensInAWindowOfItsOwn()
    {
        foreach (var file in Files("*.axaml"))
        {
            var root = XElement.Load(Path.Combine(Root(), "src", "UsbHelper.App", file)).Name.LocalName;
            Assert.True(root != "Window" || file == "MainWindow.axaml", $"{file} is a native window. Make it an InAppDialog." + Help);
        }
        // StandardsPdf lays the page out in a window that is never shown, so the PDF is light whatever look the app has.
        foreach (var file in Files("*.cs").Where(file => file is not ("MainWindow.axaml.cs" or "Report/StandardsPdf.cs")))
        {
            var text = File.ReadAllText(Path.Combine(Root(), "src", "UsbHelper.App", file));
            Assert.False(Regex.IsMatch(text, @":\s*Window\b|new Window\b"), $"{file} makes a native window." + Help);
        }
    }

    [Fact]
    public void TheListSaysWhatEachFileIsAndTheDialogsAreDialogs()
    {
        var coverage = Coverage();
        foreach (var file in Files("*.axaml"))
        {
            var entry = coverage.GetProperty(file);
            Assert.False(string.IsNullOrWhiteSpace(entry.GetProperty("how").GetString()), $"{file} needs a line in 'how'." + Help);
            var isDialog = XElement.Load(Path.Combine(Root(), "src", "UsbHelper.App", file)).Name.LocalName == "InAppDialog";
            Assert.Equal(isDialog, entry.GetProperty("kind").GetString() == "dialog");
        }
    }

    // The frame of every dialog is styled for both designs, and the new design's file is what the dialog layer carries.
    [Fact]
    public void TheDialogFrameHasAStyleInBothDesigns()
    {
        var app = Path.Combine(Root(), "src", "UsbHelper.App");
        Assert.Contains("Border.dialogcard", File.ReadAllText(Path.Combine(app, "Themes", "DefaultTheme.axaml")), StringComparison.Ordinal);
        Assert.Contains("Border.dialogcard", File.ReadAllText(Path.Combine(app, "V2Theme.axaml")), StringComparison.Ordinal);
        var frame = File.ReadAllText(Path.Combine(app, "InAppDialog.cs"));
        Assert.Contains("\"dialogcard\"", frame, StringComparison.Ordinal);
        Assert.DoesNotContain("BoxShadow", frame, StringComparison.Ordinal); // The look is in the styles, not in the code.
        Assert.Contains("V2Theme.axaml", File.ReadAllText(Path.Combine(app, "MainWindow.axaml.cs")), StringComparison.Ordinal);
        Assert.Contains("CloseOpenPopups", frame, StringComparison.Ordinal);
    }
}
