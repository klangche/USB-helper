using System.Text.Json;
using UsbHelper.App.Platform;

namespace UsbHelper.App.Tests;

public class DiagnosticsDumpTests
{
    private static readonly DumpCommand Ok = new("usb", "ok", "tool");
    private static readonly DumpCommand Broken = new("events", "broken", "missing");

    [Fact]
    public void EveryCommandIsListedWithItsOutputOrItsError()
    {
        var json = DiagnosticsDump.Write([Ok, Broken], command => command == Ok ? "speed 40" : throw new InvalidOperationException("did not start"));

        var root = JsonDocument.Parse(json).RootElement;
        Assert.Equal(DiagnosticsDump.SchemaVersion, root.GetProperty("schema_version").GetInt32());
        var sections = root.GetProperty("sections");
        Assert.Equal("speed 40", sections.GetProperty("usb")[0].GetProperty("output").GetString());
        Assert.Equal("did not start", sections.GetProperty("events")[0].GetProperty("error").GetString());
    }

    [Theory]
    [InlineData("\"USB Serial Number\" = \"ABC123\"", "ABC123")]
    [InlineData("\"kUSBSerialNumberString\" = \"XYZ987\"", "XYZ987")]
    [InlineData("\"platform_UUID\" : \"AAAA-BBBB\"", "AAAA-BBBB")]
    [InlineData("/Users/linus/Library/Logs", "linus")]
    [InlineData(@"C:\Users\linus\AppData", "linus")]
    [InlineData(@"USB\VID_046D&PID_C077\5&2A3B4C&0&2", "5&2A3B4C&0&2")]
    public void SerialNumbersAreRemoved(string text, string secret)
    {
        var redacted = DiagnosticsDump.Redact(text);

        Assert.DoesNotContain(secret, redacted, StringComparison.Ordinal);
        Assert.True(redacted.Contains("<removed>", StringComparison.Ordinal) || redacted.Contains("<user>", StringComparison.Ordinal));
    }

    [Fact]
    public void TheLinuxKernelLogLosesSerialsAndHardwareAddresses() =>
        Assert.Equal("usb 1-2: SerialNumber: <removed>\neth0 at <mac>\n<mac>: up\n/home/<user>/x",
            DiagnosticsDump.Redact("usb 1-2: SerialNumber: 0123ABC\neth0 at 00:e0:4c:68:00:01\nenx00e04c680001: up\n/home/anna/x"));

    [Fact]
    public void ALineWithoutASerialIsKept() =>
        Assert.Equal("\"IOClass\" = \"IOThunderboltPort\"", DiagnosticsDump.Redact("\"IOClass\" = \"IOThunderboltPort\""));
}
