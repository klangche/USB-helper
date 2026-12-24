using System.Diagnostics;
using UsbHelper.App.Update;

namespace UsbHelper.App.Tests;

public class LinuxInstallTests
{
    [Fact]
    public void Only_the_folder_install_sh_made_is_replaced()
    {
        var root = Directory.CreateTempSubdirectory("usbh-linux-").FullName;
        try
        {
            var app = Directory.CreateDirectory(Path.Combine(root, "usb-helper")).FullName;
            Assert.NotNull(LinuxInstall.CannotReplace(app));
            File.WriteAllText(Path.Combine(app, LinuxInstall.Marker), "");
            Assert.Null(LinuxInstall.CannotReplace(app + Path.DirectorySeparatorChar));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_script_swaps_in_a_good_package_and_keeps_the_app_for_a_bad_one(bool good)
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }
        var root = Directory.CreateTempSubdirectory("usbh-linux-").FullName;
        try
        {
            var app = Directory.CreateDirectory(Path.Combine(root, "usb-helper")).FullName;
            File.WriteAllText(Path.Combine(app, "old"), "");
            var staged = Directory.CreateDirectory(Path.Combine(root, "stage", "usb-helper")).FullName;
            var executable = Path.Combine(staged, good ? "UsbHelper" : "something-else");
            File.WriteAllText(executable, "#!/bin/sh\n");
            File.SetUnixFileMode(executable, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            var updates = Directory.CreateDirectory(Path.Combine(root, "updates")).FullName;
            var package = Path.Combine(updates, "new.tar.gz");
            Run(new ProcessStartInfo("tar") { ArgumentList = { "-czf", package, "-C", Path.Combine(root, "stage"), "usb-helper" } });

            // A process id that has ended: the script does not wait.
            var ended = Process.Start("true");
            ended.WaitForExit();
            Run(LinuxInstall.StartInfo(ended.Id, package, app));

            Assert.Equal(good, File.Exists(Path.Combine(app, "UsbHelper")));
            Assert.Equal(!good, File.Exists(Path.Combine(app, "old")));
            Assert.Equal(!good, MacOsInstall.TakeFailure(updates) != null);
            Assert.False(Directory.Exists(app + ".new"));
            Assert.False(Directory.Exists(app + ".old"));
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
