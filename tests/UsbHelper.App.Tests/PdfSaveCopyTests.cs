namespace UsbHelper.App.Tests;

/// <summary>"Save a copy" in the PDF viewer (#333): a file that cannot be written gives a message, never a crash.</summary>
public sealed class PdfSaveCopyTests
{
    [Fact]
    public async Task AFileThatCannotBeOpenedGivesAMessage()
    {
        var message = await PdfViewerWindow.TrySave(() => throw new IOException("in use"), [1]);

        Assert.Contains("in use", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AWrittenCopyGivesNoMessage()
    {
        var copy = new MemoryStream();

        Assert.Null(await PdfViewerWindow.TrySave(() => Task.FromResult<Stream?>(copy), [1, 2]));
        Assert.Equal([1, 2], copy.ToArray());
    }
}
