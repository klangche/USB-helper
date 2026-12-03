using UsbHelper.App.ViewModels;

namespace UsbHelper.App.Tests;

/// <summary>The links to the project's issue forms (#487), with the form's fields filled in by their ids.</summary>
public class SubmissionsTests
{
    [Fact]
    public void TheComputerFormLinkFillsItsFieldsAndLeavesOutEmptyOnes()
    {
        var url = Submissions.Computer("Dell Latitude 7440", null, "0.11.0-beta.51").AbsoluteUri;

        Assert.Equal("https://github.com/klangche/USB-helper/issues/new?template=computer.yml&title=Computer%3A%20Dell%20Latitude%207440"
            + "&model=Dell%20Latitude%207440&version=0.11.0-beta.51", url);
    }

    [Fact]
    public void ThePhilosophyFormLinkEscapesWhatItFillsIn()
    {
        var url = Submissions.Philosophy("Rooms & halls", "AV Team", "0.11.0").AbsoluteUri;

        Assert.Equal("https://github.com/klangche/USB-helper/issues/new?template=philosophy.yml&title=Philosophy%3A%20Rooms%20%26%20halls"
            + "&name=Rooms%20%26%20halls&from=AV%20Team&version=0.11.0", url);
    }

    // The field ids in the links are the ids in the forms.
    [Theory]
    [InlineData("computer.yml", new[] { "model", "platform", "version" })]
    [InlineData("philosophy.yml", new[] { "name", "from", "version" })]
    public void TheFieldsExistInTheForm(string form, string[] fields)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder!.FullName, "UsbHelper.slnx")))
        {
            folder = folder.Parent;
        }
        var text = File.ReadAllText(Path.Combine(folder.FullName, ".github", "ISSUE_TEMPLATE", form));

        Assert.All(fields, field => Assert.Contains($"    id: {field}\n", text, StringComparison.Ordinal));
    }

    // The wizard's link (#487): its name, and the company that signs it off, else the person; none without a name.
    [Fact]
    public void TheWizardLinksToThePhilosophyFormOnceItHasAName()
    {
        var database = UsbHelper.Core.Database.DatabaseFormats.Read(4, EmbeddedDatabase.Files()[4]);
        var wizard = new PhilosophyWizardViewModel(database) { Name = "", SignBy = "Kim" };
        Assert.Null(wizard.SendUrl);

        wizard.Name = "Our rooms";
        Assert.Contains("&name=Our%20rooms&from=Kim&", wizard.SendUrl!.AbsoluteUri, StringComparison.Ordinal);
        wizard.SignCompany = "AV Team";
        Assert.Contains("&from=AV%20Team&", wizard.SendUrl!.AbsoluteUri, StringComparison.Ordinal);
    }
}
