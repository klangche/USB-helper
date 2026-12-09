using UsbHelper.App.Settings;
using UsbHelper.Core.Diagnostics;

namespace UsbHelper.App.Tests.Settings;

/// <summary>settings.json (#126): defaults without a file, a round trip, and a broken file that is logged and left alone.</summary>
public sealed class SettingsFileTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("usbhelper-settings-tests-").FullName;
    private readonly EventLog log = new();

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private string FilePath => Path.Combine(folder, "USB-helper", "settings.json");

    [Fact]
    public void TheFileIsInTheUsersRoamingAppDataFolder()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        Assert.Equal(Path.Combine(appData, "USB-helper", "settings.json"), SettingsFile.Default.Path);
    }

    [Fact]
    public void NoFileMeansDefaults()
    {
        var settings = new SettingsFile(FilePath).Load(log);

        Assert.True(settings.CheckForUpdatesAtStart);
        Assert.True(settings.DownloadDatabaseUpdates);
        Assert.True(settings.OfferBetas);
        Assert.False(settings.RememberCheckedProfiles);
        Assert.False(settings.IgnoreThisComputer);
        Assert.Empty(settings.CheckedOperatingSystems);
        Assert.Empty(settings.CheckedComputers);
        Assert.Equal("", settings.CompanyName);
        Assert.Equal("TopToBottom", settings.OverviewLayout); // #695: the overview in the PDF, not ticked in the export.
        Assert.True(settings.OverviewInPdf);
        Assert.False(settings.OverviewInExport);
        Assert.False(File.Exists(FilePath)); // Nothing is written until a setting changes.
    }

    [Fact]
    public void WhatIsSavedIsLoaded()
    {
        var file = new SettingsFile(FilePath);
        var saved = new AppSettings
        {
            CheckForUpdatesAtStart = false,
            OfferBetas = false,
            RememberCheckedProfiles = true,
            IgnoreThisComputer = true,
            CheckedOperatingSystems = ["windows-amd"],
            CheckedComputers = ["lenovo-21k5", "dell-xps"],
            CompanyName = "Acme AB",
            OverviewLayout = "Circles",
            OverviewInPdf = false,
            OverviewInExport = true,
        };

        file.Save(saved);
        var loaded = file.Load(log);

        Assert.False(loaded.CheckForUpdatesAtStart);
        Assert.False(loaded.OfferBetas);
        Assert.True(loaded.RememberCheckedProfiles);
        Assert.True(loaded.IgnoreThisComputer);
        Assert.Equal(["windows-amd"], loaded.CheckedOperatingSystems);
        Assert.Equal(["lenovo-21k5", "dell-xps"], loaded.CheckedComputers);
        Assert.Equal("Acme AB", loaded.CompanyName);
        Assert.Equal(("Circles", false, true), (loaded.OverviewLayout, loaded.OverviewInPdf, loaded.OverviewInExport));
    }

    [Fact]
    public void AMissingSettingKeepsItsDefault()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, """{ "offerBetas": false }""");

        var settings = new SettingsFile(FilePath).Load(log);

        Assert.True(settings.CheckForUpdatesAtStart);
        Assert.False(settings.OfferBetas);
        Assert.Equal("", settings.CompanyName); // A settings.json from before #228.
    }

    // The beta's database format setting is gone (#389): a saved value is ignored, and the other settings still load.
    [Fact]
    public void AnOldDatabaseFormatIsIgnored()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, """{ "databaseFormat": 3, "offerBetas": false }""");

        var settings = new SettingsFile(FilePath).Load(log);

        Assert.False(settings.OfferBetas);
        Assert.Empty(log.Entries);
    }

    [Fact]
    public void ANullCompanyNameIsEmpty()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, """{ "companyName": null }""");

        Assert.Equal("", new SettingsFile(FilePath).Load(log).CompanyName);
    }

    [Theory]
    [InlineData("{ this is not json")]
    [InlineData("""{ "offerBetas": "maybe" }""")]
    [InlineData("null")]
    [InlineData("")]
    public void ABrokenFileGivesDefaultsIsLoggedAndIsLeftAsItIs(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, content);

        var settings = new SettingsFile(FilePath).Load(log);

        Assert.True(settings.CheckForUpdatesAtStart);
        Assert.True(settings.OfferBetas);
        Assert.False(settings.RememberCheckedProfiles);
        Assert.Contains(log.Entries, entry => entry.Text.StartsWith($"Settings file {FilePath} could not be read", StringComparison.Ordinal)
            && entry.Text.EndsWith("; using the defaults", StringComparison.Ordinal));
        Assert.Equal(content, File.ReadAllText(FilePath));
    }
}
