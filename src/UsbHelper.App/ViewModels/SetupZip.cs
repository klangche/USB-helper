using System.IO.Compression;

namespace UsbHelper.App.ViewModels;

/// <summary>The setup export (#135) when more than one part is ticked: one zip with the files in the given order.</summary>
public static class SetupZip
{
    public static void Write(Stream output, IEnumerable<(string Name, byte[] Content)> files)
    {
        using var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
        foreach (var (name, content) in files)
        {
            using var entry = zip.CreateEntry(name).Open();
            entry.Write(content);
        }
    }
}
