using UsbHelper.App.ViewModels;
using UsbHelper.Core.Diagnostics;

namespace UsbHelper.App.Tests;

public class LogPageTests
{
    [Fact]
    public void TheStartIsShortPlainAndWithoutLinksWhileTheFileKeepsEverything()
    {
        var log = new EventLog();
        var page = new LogViewModel(log);
        log.Add("Company: Acme");
        log.Add("Licensed to: a@example.com");
        log.Add("Loading database");
        log.Add("USB-IF base source: https://example.com/tb.h");
        log.Add("Ochno: using guides/ochno-2026-12-06.yaml (signed off)");
        log.Add("Database in use: v6, built in, 2026-12-29 (c12cb73)");
        log.Add("USB devices read: 3 controllers, 0 devices");
        log.Add("Finding (macos-intel, detected): This computer: 0 external displays.");
        log.Add("Results: Within limits on: MacBook Pro (16-inch, 2021), measured, macos-intel, windows-amd, windows-intel");
        log.Add("Tree:\nMacBook Pro");
        log.Add("Following USB changes");
        log.Add("Connected: Brio on Port 1");

        var texts = page.Lines.Skip(1).Select(line => line[10..]).ToList();

        Assert.Equal(
            ["Pro unlocked for Acme", "Database from 29 December", "3 USB controllers, no USB devices connected",
                "Within limits: this computer, macOS, Windows", "Watching for USB changes", "Connected: Brio on Port 1"],
            texts);
        Assert.Contains("https://example.com/tb.h", page.Export(), StringComparison.Ordinal);
    }
}
