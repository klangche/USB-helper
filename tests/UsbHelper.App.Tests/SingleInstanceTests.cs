namespace UsbHelper.App.Tests;

public sealed class SingleInstanceTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("usb-helper-instance").FullName;
    private readonly string install = Guid.NewGuid().ToString("N");

    public void Dispose() => Directory.Delete(folder, recursive: true);

    [Fact]
    public async Task A_second_start_gets_no_lock_and_shows_the_first()
    {
        using var first = SingleInstance.Start(folder, install);
        Assert.NotNull(first);
        var shown = new TaskCompletionSource();
        first.OnShow(shown.SetResult);

        Assert.Null(SingleInstance.Start(folder, install));
        await shown.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public void A_start_before_the_window_exists_is_remembered()
    {
        using var first = SingleInstance.Start(folder, install)!;
        Assert.Null(SingleInstance.Start(folder, install));

        using var shown = new ManualResetEventSlim();
        first.OnShow(shown.Set);
        Assert.True(shown.Wait(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public void Another_install_runs_beside_it()
    {
        using var first = SingleInstance.Start(folder, install);
        using var other = SingleInstance.Start(folder, install + "-beta");
        Assert.NotNull(other);
    }

    [Fact]
    public void The_next_start_runs_once_the_first_is_gone()
    {
        // A crash releases the lock the same way: the system closes the file. The file itself stays behind.
        SingleInstance.Start(folder, install)!.Dispose();
        using var next = SingleInstance.Start(folder, install);
        Assert.NotNull(next);
    }

    [Fact]
    public async Task A_start_during_the_first_ones_exit_takes_over()
    {
        var first = SingleInstance.Start(folder, install)!;
        first.StopAnswering();
        var second = Task.Run(() => SingleInstance.Start(folder, install));
        await Task.Delay(300);
        first.Dispose();
        using var next = await second;
        Assert.NotNull(next);
    }
}
