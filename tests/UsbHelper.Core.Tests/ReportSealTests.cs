using System.Security.Cryptography;
using System.Text;
using UsbHelper.Core.Export;
using Xunit;

namespace UsbHelper.Core.Tests;

public class ReportSealTests
{
    private static readonly byte[] Key = RandomNumberGenerator.GetBytes(32);
    private const string Report = "{\"format\": 2, \"log\": \"SECRETLOG å\"}";

    [Fact]
    public void A_sealed_report_opens_again_and_shows_only_the_note()
    {
        var file = Encoding.UTF8.GetString(ReportSeal.Seal(Encoding.UTF8.GetBytes(Report), Key));

        Assert.Equal(Report, ReportSeal.Open(file, Key));
        Assert.DoesNotContain("SECRETLOG", file);
        Assert.Contains("Created and developed by Klangche", file);
    }

    [Fact]
    public void An_older_readable_file_is_returned_as_it_is()
    {
        Assert.Equal(Report, ReportSeal.Open(Report, Key));
        Assert.Equal(Report, ReportSeal.Open(Report, null));
    }

    [Fact]
    public void Without_the_right_key_or_with_changed_data_it_does_not_open()
    {
        var file = Encoding.UTF8.GetString(ReportSeal.Seal(Encoding.UTF8.GetBytes(Report), Key));

        Assert.Throws<NotSupportedException>(() => ReportSeal.Open(file, null));
        Assert.Throws<NotSupportedException>(() => ReportSeal.Open(file, RandomNumberGenerator.GetBytes(32)));
        Assert.Throws<NotSupportedException>(() => ReportSeal.Open("{\"encryption\":\"usb-helper-encrypted\",\"encryption_version\":1,\"data\":\"AAAA\"}", Key));
        Assert.Throws<NotSupportedException>(() => ReportSeal.Open("{\"encryption\":\"usb-helper-encrypted\",\"encryption_version\":2}", Key));
    }
}
