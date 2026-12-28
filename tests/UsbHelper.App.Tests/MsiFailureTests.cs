using System.Text;
using UsbHelper.App.Update;

namespace UsbHelper.App.Tests;

public sealed class MsiFailureTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("usb-helper-msi").FullName;

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private void Started(string log = "")
    {
        MsiInstall.Expect(Path.Combine(folder, "usb-helper-0.19.0-beta.87-windows-x64.msi"));
        if (log.Length > 0)
        {
            File.WriteAllText(Path.Combine(folder, MsiInstall.LogFile), log, Encoding.Unicode); // as msiexec writes it
        }
    }

    [Fact]
    public void Success_with_the_old_version_is_said_as_such()
    {
        Started("MainEngineThread is returning 0");
        Assert.Contains("old files", MsiInstall.TakeFailure(folder, "0.19.0-beta.82"));
    }

    [Fact]
    public void Nothing_to_say_without_an_update() => Assert.Null(MsiInstall.TakeFailure(folder, "0.19.0-beta.82"));

    [Fact]
    public void Nothing_to_say_when_the_new_version_runs()
    {
        Started("MainEngineThread is returning 0");
        Assert.Null(MsiInstall.TakeFailure(folder, "0.19.0-beta.87"));
    }

    [Fact]
    public void The_old_version_still_running_is_a_failure_said_once()
    {
        Started();
        Assert.NotNull(MsiInstall.TakeFailure(folder, "0.19.0-beta.82"));
        Assert.Null(MsiInstall.TakeFailure(folder, "0.19.0-beta.82"));
    }

    [Fact]
    public void Says_what_Windows_reported()
    {
        Started("Error 1303. The installer has insufficient privileges.\r\nMSI (s): MainEngineThread is returning 1603\r\n");
        var reason = MsiInstall.TakeFailure(folder, "0.19.0-beta.82")!;
        Assert.Contains("1603", reason);
        Assert.Contains("Error 1303. The installer has insufficient privileges.", reason);
    }

    [Fact]
    public void Says_to_restart_when_files_were_in_use()
    {
        Started("Windows Installer requires a system restart.\r\n");
        Assert.Contains("3010", MsiInstall.TakeFailure(folder, "0.19.0-beta.82"));
    }
}
