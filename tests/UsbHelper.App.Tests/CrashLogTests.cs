using UsbHelper.Core.Diagnostics;

namespace UsbHelper.App.Tests;

public sealed class CrashLogTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "crashlog-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static LogEntry Entry(string text) => new(DateTimeOffset.Now, text);

    [Fact]
    public void A_clean_exit_leaves_nothing_to_report()
    {
        var first = new CrashLog(folder, 100, _ => false);
        first.Append(Entry("hello"));
        first.Clean();

        var second = new CrashLog(folder, 101, _ => false);

        Assert.Null(second.PendingText());
        Assert.Empty(Directory.GetFiles(folder, "100.*"));
    }

    [Fact]
    public void A_run_that_never_cleaned_up_is_offered_with_its_log()
    {
        var first = new CrashLog(folder, 100, _ => false);
        first.Append(Entry("before the crash"));
        first.Unhandled(new InvalidOperationException("boom"));

        var second = new CrashLog(folder, 101, _ => false);

        var text = second.PendingText();
        Assert.NotNull(text);
        Assert.Contains("before the crash", text);
        Assert.Contains("Unhandled exception: System.InvalidOperationException: boom", text);
    }

    [Fact]
    public void A_run_that_is_still_going_is_not_a_crash()
    {
        var first = new CrashLog(folder, 100, _ => false);
        first.Append(Entry("running"));

        var second = new CrashLog(folder, 101, pid => pid == 100);

        Assert.Null(second.PendingText());
    }

    [Fact]
    public void Dismiss_forgets_the_crash()
    {
        var first = new CrashLog(folder, 100, _ => false);
        first.Append(Entry("x"));
        var second = new CrashLog(folder, 101, _ => false);

        second.Dismiss();

        Assert.Null(second.PendingText());
    }

    [Fact]
    public void The_log_drops_its_oldest_half_past_the_limit()
    {
        var log = new CrashLog(folder, 100, _ => false);
        var line = new string('x', 1000);
        for (var i = 0; i < 400; i++)
        {
            log.Append(Entry($"{i} {line}"));
        }

        var size = new FileInfo(Path.Combine(folder, "100.log")).Length;
        Assert.InRange(size, 1, CrashLog.MaxBytes);
        Assert.Contains("399 ", File.ReadAllText(Path.Combine(folder, "100.log")));
    }

    [Fact]
    public void The_home_folder_is_removed_from_an_exception()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        var text = CrashLog.Scrub($"at X in {Path.Combine(home, "src", "a.cs")}");

        Assert.DoesNotContain(home, text);
    }
}
