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
    [InlineData(@"""FriendlyName"":  ""Headset (Anna\u0027s Buds)""")]
    [InlineData(@"""KeyName"":  ""DEVPKEY_Device_FriendlyName"",  ""Data"":  ""Anna's Speaker""")]
    [InlineData("product=Anna's Mouse")]
    public void APersonsNameIsTakenOutOfADevicesName(string output) =>
        Assert.DoesNotContain("Anna", DiagnosticsDump.Redact(output), StringComparison.Ordinal);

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
    public void ASerialInsideAnEventMessageKeepsTheJsonAroundIt() =>
        Assert.Equal("\"Message\":  \"SerialNumber: <removed>\",", DiagnosticsDump.Redact("\"Message\":  \"SerialNumber: ABC123\","));

    [Fact]
    public void ALineWithoutASerialIsKept() =>
        Assert.Equal("\"IOClass\" = \"IOThunderboltPort\"", DiagnosticsDump.Redact("\"IOClass\" = \"IOThunderboltPort\""));

    // The shapes the commands really print (#1181): ConvertTo-Json doubles each backslash and Windows PowerShell 5.1
    // writes & as \u0026; system_profiler and ioreg name their ids in several ways. SECRET stands for the identifier.
    [Theory]
    [InlineData(@"""InstanceId"":  ""USB\\VID_046D\u0026PID_C077\\SECRET""")]
    [InlineData(@"""InstanceId"":  ""USB\\VID_046D&PID_C077\\SECRET""")]
    [InlineData(@"""Data"":  ""USB\\VID_046D\u0026PID_C077\u0026MI_00\\SECRET""")]
    [InlineData(@"""InstanceId"":  ""USBSTOR\\DISK\u0026VEN_X\u0026PROD_Y\\SECRET\u00260""")]
    [InlineData(@"""InstanceId"":  ""USB4\\VID_8086\u0026PID_463E\\SECRET""")]
    [InlineData(@"""Message"":  ""Device SWD\\WPDBUSENUM\\_??_USBSTOR#Disk\u0026Ven_X\u0026Prod_Y#SECRET\u00260#{53f56307-b6bf-11d0-94f2-00a0c91efb8b} was configured.""")]
    [InlineData("\"KeyName\":  \"DEVPKEY_Device_ContainerId\",\r\n    \"Data\":  \"{SECRET}\"")]
    [InlineData(@"""serial_num"" : ""SECRET""")]
    [InlineData(@"""device_serial"" : ""SECRET""")]
    [InlineData(@"""_spdisplays_display-serial-number"" : ""SECRET""")]
    [InlineData(@"""spcamera_unique-id"" : ""SECRET""")]
    [InlineData(@"""switch_uid_key"" : ""SECRET""")]
    [InlineData(@"""domain_uuid_key"" : ""SECRET""")]
    [InlineData(@"""volume_uuid"" : ""SECRET""")]
    [InlineData(@"""kUSBContainerID"" = ""SECRET""")]
    [InlineData(@"""IOPlatformUUID"" = ""SECRET""")]
    [InlineData(@"""Message"":  ""Not migrated.\r\nUSB\\VID_046D\u0026PID_C077\\SECRET""")]
    [InlineData(@"""Message"":  ""Id:\tUSBSTOR\\Disk\u0026Ven_X\u0026Prod_Y\\SECRET\u00260""")]
    [InlineData(@"""InstanceId"":  ""USB\\VID_04E8\u0026PID_6860\u0026MS_COMP_MTP\u0026SAMSUNG_Android\\SECRET""")]
    [InlineData(@"""IOCalloutDevice"" = ""/dev/cu.usbserial-SECRET""")]
    [InlineData(@"""IODialinDevice"" = ""/dev/tty.usbserial-SECRET""")]
    [InlineData(@"""IOTTYDevice"" = ""usbserial-SECRET""")]
    [InlineData(@"""IOTTYSuffix"" = ""SECRET""")]
    [InlineData(@"""IOAudioEngineGlobalUniqueID"" = ""AppleUSBAudioEngine:Jabra:Speak:SECRET:1,2""")]
    [InlineData(@"""PhysicalDeviceUniqueID"" = ""SECRET""")]
    [InlineData(@"""InstanceId"":  ""USB\\VID_04E8\u0026PID_6860\u0026Modem-X.1\\SECRET""")]
    [InlineData(@"usb 1-2: SerialNumber: AB\SECRET")]
    [InlineData(@"usb 1-2: SerialNumber: AB""SECRET")]
    [InlineData(@"""Message"":  ""SerialNumber: AB\u0026SECRET""")]
    public void IdentifiersInRealOutputShapesAreRemoved(string text)
    {
        var redacted = DiagnosticsDump.Redact(text);

        Assert.DoesNotContain("SECRET", redacted, StringComparison.Ordinal);
        Assert.Contains("<removed>", redacted, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"UID\" = 6075765392175104", "6075765392175104")]
    [InlineData("\"UID\" = 0x05ac1234abcd", "0x05ac1234abcd")]
    [InlineData("\"IOMACAddress\" = <00e04c680001>", "00e04c680001")]
    [InlineData("\"DROM\" = <39000000000000ab5ec0e7>", "ab5ec0e7")]
    [InlineData("\"UsbDeviceSignature\" = <ac05a81200015345435245543400ff>", "534543524554")]
    public void HexAndNumberIdsAreRemoved(string text, string secret) =>
        Assert.DoesNotContain(secret, DiagnosticsDump.Redact(text), StringComparison.Ordinal);

    [Theory]
    [InlineData(@"""InstanceId"":  ""USB\\ROOT_HUB30\\4\u00261A2B\u00260\u00260""")]
    [InlineData(@"""kOSBundleDextUniqueIdentifier"" = <0123abcd>")]
    [InlineData(@"""spcamera_model-id"" : ""UVC Camera VendorID_1133 ProductID_2093""")]
    [InlineData("\"iSerialNumber\" = 3")]
    public void WhatIsNotAnIdentifierIsKept(string text) => Assert.Equal(text, DiagnosticsDump.Redact(text));
}
