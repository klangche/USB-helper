using System.Diagnostics;
using UsbHelper.App.Update;

namespace UsbHelper.App.Tests.Update;

/// <summary>The macOS app replacing itself from a downloaded .dmg once it has quit (#450).</summary>
public sealed class MacOsInstallTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("usbhelper-macos-install-tests-").FullName;

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public void TheScriptRunsInShWithThePidTheDmgAndTheApp()
    {
        var start = MacOsInstall.StartInfo(4242, "/tmp/u/usb-helper-0.11.0-macos-universal.dmg", "/Applications/USB-helper.app");

        Assert.Equal("/bin/sh", start.FileName);
        Assert.False(start.UseShellExecute);
        Assert.Equal(
            ["-c", MacOsInstall.Script, "usb-helper-update", "4242", "/tmp/u/usb-helper-0.11.0-macos-universal.dmg", "/Applications/USB-helper.app",
                Path.Combine(Path.GetDirectoryName("/tmp/u/usb-helper-0.11.0-macos-universal.dmg")!, MacOsInstall.FailureFile)], // "\tmp\u\..." on Windows
            start.ArgumentList);
    }

    [Fact]
    public void TheBundleIsTheAppFolderAboveTheRuntimeFolder()
    {
        var runtime = Path.Combine(root, "Applications", "USB-helper.app", "Contents", "Resources", "osx-arm64");

        Assert.Equal(Path.Combine(root, "Applications", "USB-helper.app"), MacOsInstall.Bundle(runtime));
        Assert.Null(MacOsInstall.Bundle(Path.Combine(root, "bin", "Release")));
    }

    [Fact]
    public void AnAppInAWritableFolderCanReplaceItself()
    {
        Assert.Null(MacOsInstall.CannotReplace(Path.Combine(root, "USB-helper.app")));
        Assert.Empty(Directory.GetFileSystemEntries(root)); // the probe is gone
    }

    [Fact]
    public void AnAppOutsideABundleOrInAMissingFolderCannotReplaceItself()
    {
        Assert.Equal("the app does not run from USB-helper.app", MacOsInstall.CannotReplace(null));
        Assert.EndsWith("is not writable", MacOsInstall.CannotReplace(Path.Combine(root, "missing", "USB-helper.app")));
    }

    // The script itself, with fake hdiutil and open; needs /bin/sh, so not on Windows.
    [Fact]
    public void TheScriptSwapsInTheNewAppDeletesTheDmgAndOpensIt()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var (app, dmg, opened) = Fixture(attachWorks: true);
        File.WriteAllText(Path.Combine(root, MacOsInstall.FailureFile), "an older failure");

        Run(dmg, app);

        Assert.Equal("new", File.ReadAllText(Path.Combine(app, "Contents", "version")));
        Assert.False(Directory.Exists(app + ".old"));
        Assert.False(Directory.Exists(app + ".new"));
        Assert.False(File.Exists(dmg));
        Assert.Equal(app, File.ReadAllText(opened).Trim());
        Assert.Null(MacOsInstall.TakeFailure(root)); // a success clears an older failure
    }

    [Fact]
    public void WhenTheCopyFailsHalfwayTheOldAppStaysAndTheNextStartLearnsWhy()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var (app, dmg, opened) = Fixture(attachWorks: true, dittoWorks: false);

        Run(dmg, app);

        Assert.Equal("old", File.ReadAllText(Path.Combine(app, "Contents", "version")));
        Assert.False(Directory.Exists(app + ".old"));
        Assert.False(Directory.Exists(app + ".new"));
        Assert.False(File.Exists(dmg));
        Assert.Equal(app, File.ReadAllText(opened).Trim());
        Assert.Equal($"the new app could not be copied next to {app}", MacOsInstall.TakeFailure(root));
        Assert.Null(MacOsInstall.TakeFailure(root)); // read once
    }

    [Fact]
    public void WhenTheDmgCannotBeAttachedTheOldAppStaysAndOpens()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var (app, dmg, opened) = Fixture(attachWorks: false);

        Run(dmg, app);

        Assert.Equal("old", File.ReadAllText(Path.Combine(app, "Contents", "version")));
        Assert.Equal(app, File.ReadAllText(opened).Trim());
        Assert.Equal("the downloaded .dmg could not be opened", MacOsInstall.TakeFailure(root));
    }

    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    // An installed app with "old" in it, a "dmg" whose attach copies in an app with "new", and open writing its argument.
    private (string App, string Dmg, string Opened) Fixture(bool attachWorks, bool dittoWorks = true)
    {
        var app = Path.Combine(root, "Applications", "USB-helper.app");
        Directory.CreateDirectory(Path.Combine(app, "Contents"));
        File.WriteAllText(Path.Combine(app, "Contents", "version"), "old");
        var image = Path.Combine(root, "image", "USB-helper.app", "Contents");
        Directory.CreateDirectory(image);
        File.WriteAllText(Path.Combine(image, "version"), "new");
        var dmg = Path.Combine(root, "usb-helper-0.11.0-macos-universal.dmg");
        File.WriteAllText(dmg, "dmg");
        var opened = Path.Combine(root, "opened");
        var bin = Path.Combine(root, "bin");
        Directory.CreateDirectory(bin);
        // hdiutil attach ... -mountpoint <dir> <dmg>: copies the image into <dir>; detach does nothing.
        Fake(bin, "hdiutil", attachWorks
            ? $"""
              if [ "$1" = attach ]; then
                while [ "$1" != -mountpoint ]; do shift; done
                cp -R '{Path.Combine(root, "image")}'/. "$2"
              fi
              """
            : """[ "$1" = attach ] && exit 1""");
        // A failing ditto copies part of the app first, as a full disk would.
        Fake(bin, "ditto", dittoWorks ? """cp -R "$1" "$2" """ : """mkdir -p "$2/Contents"; exit 1""");
        Fake(bin, "open", $"""echo "$1" > '{opened}'""");
        return (app, dmg, opened);
    }

    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    private static void Fake(string bin, string name, string body)
    {
        var path = Path.Combine(bin, name);
        File.WriteAllText(path, $"#!/bin/sh\n{body}\nexit 0\n");
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    // The script with an exited process id (this one's child, already gone), so it does not wait.
    private void Run(string dmg, string app)
    {
        using var gone = Process.Start(new ProcessStartInfo("/bin/sh", "-c true") { UseShellExecute = false })!;
        gone.WaitForExit();
        var start = MacOsInstall.StartInfo(gone.Id, dmg, app);
        start.Environment["PATH"] = $"{Path.Combine(root, "bin")}:{Environment.GetEnvironmentVariable("PATH")}";
        using var script = Process.Start(start)!;
        Assert.True(script.WaitForExit(TimeSpan.FromSeconds(30)));
    }
}
