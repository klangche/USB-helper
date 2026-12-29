namespace UsbHelper.App;

/// <summary>
/// The key of the encrypted report and export files. Never in the source: the GenerateReportKey target in
/// UsbHelper.App.csproj writes ReportKey.g.cs from USBH_REPORT_KEY, which CI sets on beta and release builds. Without it
/// (local, fork, pull request and test builds) files are written readable, and encrypted files cannot be opened.
/// </summary>
internal static partial class ReportKey
{
    public static byte[]? Value { get; } = Load();

    private static byte[]? Load()
    {
        byte[]? key = null;
        Add(ref key);
        return key;
    }

    static partial void Add(ref byte[]? key);
}
