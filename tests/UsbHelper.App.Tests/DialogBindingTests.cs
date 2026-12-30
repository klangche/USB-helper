namespace UsbHelper.App.Tests;

/// <summary>A dialog is drawn inside the main window (#637), so <c>$parent[Window]</c> in one finds the main window, not the
/// dialog: the wizard's "Which count" list was empty.</summary>
public class DialogBindingTests
{
    [Fact]
    public void NoDialogBindsThroughAWindow()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !Directory.Exists(Path.Combine(directory.FullName, "src", "UsbHelper.App")))
        {
            directory = directory.Parent;
        }
        var wrong = Directory.GetFiles(Path.Combine(directory!.FullName, "src", "UsbHelper.App"), "*.axaml")
            .Select(file => (Name: Path.GetFileName(file), Xaml: File.ReadAllText(file)))
            .Where(file => file.Xaml.Contains("<app:InAppDialog", StringComparison.Ordinal) && file.Xaml.Contains("$parent[Window]", StringComparison.Ordinal))
            .Select(file => file.Name);
        Assert.Empty(wrong);
    }
}
