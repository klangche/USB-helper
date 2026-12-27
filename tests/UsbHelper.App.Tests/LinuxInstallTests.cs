using System.Diagnostics;
using UsbHelper.App.Update;

namespace UsbHelper.App.Tests;

public class LinuxInstallTests
{
    [Fact]
    public void Only_an_AppImage_in_a_writable_folder_replaces_itself()
    {
        Assert.NotNull(LinuxInstall.CannotReplace(null));
        Assert.Null(LinuxInstall.CannotReplace(Path.Combine(Path.GetTempPath(), "USB-helper-linux-x64.AppImage")));
    }

    [Fact]
    public void Another_programs_AppImage_is_not_taken_for_ours()
    {
        var mount = Path.Combine(Path.GetTempPath(), ".mount_abc");
        var inside = Path.Combine(mount, "app") + Path.DirectorySeparatorChar;

        Assert.Equal("/a/USB-helper.AppImage", LinuxInstall.Own("/a/USB-helper.AppImage", mount, inside));
        Assert.Null(LinuxInstall.Own("/a/Editor.AppImage", mount + "-editor", inside));
        Assert.Null(LinuxInstall.Own("/a/Editor.AppImage", null, inside));
        Assert.Null(LinuxInstall.Own(null, mount, inside));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_script_puts_the_new_file_in_place_and_keeps_the_old_one_when_it_cannot(bool downloaded)
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }
        var root = Directory.CreateTempSubdirectory("usbh-linux-").FullName;
        try
        {
            var app = Path.Combine(root, "USB-helper.AppImage");
            File.WriteAllText(app, "#!/bin/sh\n# old\n");
            File.SetUnixFileMode(app, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            var updates = Directory.CreateDirectory(Path.Combine(root, "updates")).FullName;
            var file = Path.Combine(updates, "new.AppImage");
            if (downloaded)
            {
                File.WriteAllText(file, "#!/bin/sh\n# new\n");
            }

            // A process id that has ended: the script does not wait.
            var ended = Process.Start("true");
            ended.WaitForExit();
            Run(LinuxInstall.StartInfo(ended.Id, file, app));

            Assert.Contains(downloaded ? "# new" : "# old", File.ReadAllText(app));
            Assert.Equal(!downloaded, MacOsInstall.TakeFailure(updates) != null);
            Assert.Equal([app], Directory.GetFiles(root)); // no staging file left
            Assert.False(File.Exists(file));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static void Run(ProcessStartInfo start)
    {
        using var process = Process.Start(start)!;
        Assert.True(process.WaitForExit(20000));
    }
}
