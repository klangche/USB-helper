using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace UsbHelper.App;

/// <summary>
/// One running app per install (#1369). The first start holds a lock file, which the system releases when the process ends
/// in any way, so a crash never blocks the next start. A later start of the same install asks the first one, over a named
/// pipe, to show its window, and ends. Another install (the Store app beside a beta) has its own lock.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private readonly FileStream? held;
    private readonly CancellationTokenSource stop = new();
    private readonly object gate = new();
    private Action? show;
    private bool asked;

    private SingleInstance(FileStream? held, string? pipe)
    {
        this.held = held;
        if (pipe != null)
        {
            _ = Task.Run(() => Answer(pipe, stop.Token));
        }
    }

    /// <summary>
    /// This run's claim, or null when the install already runs and this start has to end. An install that is just closing
    /// is waited for. When the lock file cannot be made at all, the app starts without one.
    /// </summary>
    /// <param name="folder">The user's own folder for the lock file.</param>
    /// <param name="install">What tells this install from another: the app's folder.</param>
    public static SingleInstance? Start(string folder, string install)
    {
        // Windows paths ignore case, and the folder is spelled as this start was launched.
        if (OperatingSystem.IsWindows())
        {
            install = install.ToUpperInvariant();
        }
        // The user is part of the name: Windows pipe names are shared by everyone on the computer.
        var name = "usbh-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{Environment.UserName}\n{install}")))[..16];
        var path = Path.Combine(folder, name + ".lock");
        var until = DateTime.UtcNow + Wait;
        while (true)
        {
            try
            {
                Directory.CreateDirectory(folder);
                return new(new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None), name);
            }
            catch (UnauthorizedAccessException)
            {
                return new(null, null);
            }
            catch (IOException) when (!File.Exists(path))
            {
                return new(null, null); // a failing disk, not a running app
            }
            catch (IOException)
            {
                if (Ask(name) || DateTime.UtcNow > until)
                {
                    return null;
                }
                Thread.Sleep(100); // it is closing: take over once it is gone
            }
        }
    }

    /// <summary>Runs <paramref name="action"/> for each later start, also for one that came before this call.</summary>
    public void OnShow(Action action)
    {
        bool waiting;
        lock (gate)
        {
            show = action;
            waiting = asked;
            asked = false;
        }
        if (waiting)
        {
            action();
        }
    }

    /// <summary>The app is closing: a start from now on waits for the lock instead of being told the window is shown.</summary>
    public void StopAnswering() => stop.Cancel();

    public void Dispose()
    {
        StopAnswering();
        held?.Dispose();
    }

    private async Task Answer(string name, CancellationToken stopped)
    {
        while (!stopped.IsCancellationRequested)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(stopped);
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(stopped);
                limit.CancelAfter(Wait);
                await pipe.WriteAsync(BitConverter.GetBytes(Environment.ProcessId), limit.Token);
                // The other start answers once it has handed over the right to come to the front.
                if (await pipe.ReadAsync(new byte[1], limit.Token) == 1)
                {
                    Show();
                }
            }
            catch (OperationCanceledException)
            {
                // Closing, or a start that never answered.
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                await Task.Delay(500, CancellationToken.None);
            }
        }
    }

    private void Show()
    {
        Action? action;
        lock (gate)
        {
            action = show;
            asked = action == null;
        }
        action?.Invoke();
    }

    // True when the running app took the request.
    private static bool Ask(string name)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.CurrentUserOnly);
            pipe.Connect(500);
            var pid = new byte[4];
            pipe.ReadExactly(pid);
            // Windows lets only the program the person just started bring a window to the front: pass that on.
            if (OperatingSystem.IsWindows())
            {
                AllowSetForegroundWindow(BitConverter.ToInt32(pid));
            }
            pipe.WriteByte(1);
            return true;
        }
        catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(int processId);
}
