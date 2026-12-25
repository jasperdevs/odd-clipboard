using System.IO;
using System.IO.Pipes;
using System.Text;
using OddClipboard.Commands;

namespace OddClipboard.Services;

/// <summary>
/// Only one OddClipboard runs for each user. Another one passes on what it was told and leaves. That is how the command
/// line reaches the open app, and how a desktop without shortcuts for apps opens the window.
/// </summary>
internal static partial class SingleInstance
{
    private const int AtOnce = 64;
    private static string LockFile => Path.Combine(AppPaths.Data, "running.lock");
    private static FileStream? _lock;
    private static CancellationTokenSource? _stop;

    /// <summary>
    /// A copy with a data folder of its own, for tests, is another one. command/src/main.rs makes the same name. The hash is
    /// only there to make a name of a path: the system itself lets nobody else open the pipe.
    /// </summary>
    internal static string PipeName(string data)
    {
        ulong hash = 14695981039346656037;
        foreach (byte one in Encoding.UTF8.GetBytes(data))
            hash = (hash ^ (byte)(OperatingSystem.IsWindows() && one is >= (byte)'A' and <= (byte)'Z' ? one + 32 : one)) * 1099511628211;
        return $"OddClipboard-{hash:x16}";
    }

    /// <summary>A locked file, because the system lets go of it whatever way the app ends.</summary>
    public static bool TryBecomeTheOne(TimeSpan wait)
    {
        for (var time = System.Diagnostics.Stopwatch.StartNew(); ;)
        {
            try
            {
                Directory.CreateDirectory(AppPaths.Data);
                _lock = new FileStream(LockFile, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                return true;
            }
            catch (IOException) when (time.Elapsed < wait)
            {
                Thread.Sleep(50); // an update that just ended the old one, or a command that is about to finish
            }
            catch (IOException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return true; // nobody can lock a file here, and starting without is better than not at all
            }
        }
    }

    public static void Release()
    {
        StopListening();
        _lock?.Dispose();
        _lock = null;
    }

    /// <summary>Does what commands say from now on. Each one gets a thread of its own, so a slow one holds up no other.</summary>
    public static void Listen(Action<Stream> answer)
    {
        _stop = new CancellationTokenSource();
        _ = Task.Run(() => ListenAsync(answer, _stop.Token));
    }

    public static void StopListening() => _stop?.Cancel();

    private static NamedPipeServerStream Open(string name) => new(name, PipeDirection.InOut, AtOnce, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

    private static async Task ListenAsync(Action<Stream> answer, CancellationToken stop)
    {
        NamedPipeServerStream? pipe = null;
        while (!stop.IsCancellationRequested)
        {
            try
            {
                pipe ??= Open(PipeName(AppPaths.Data));
                await pipe.WaitForConnectionAsync(stop).ConfigureAwait(false);
                // The next one is there before this one can end. In between, those who wait would be turned away.
                var one = pipe;
                pipe = null;
                try
                {
                    pipe = Open(PipeName(AppPaths.Data));
                }
                finally
                {
                    _ = Task.Factory.StartNew(() => Serve(one, answer), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Warning("commands", ex.Message);
                pipe?.Dispose();
                pipe = null;
                await Task.Delay(500, CancellationToken.None).ConfigureAwait(false);
            }
        }

        pipe?.Dispose();
    }

    private static void Serve(NamedPipeServerStream pipe, Action<Stream> answer)
    {
        using (pipe)
        {
            try
            {
                answer(pipe);
                if (OperatingSystem.IsWindows())
                    pipe.WaitForPipeDrain(); // closing it would throw away what was not read yet
            }
            catch (IOException)
            {
                // The command was stopped.
            }
            catch (Exception ex)
            {
                Log.Error("commands", ex);
            }
        }
    }

    /// <summary>One command and no more, for the command of Windows while the app is closed.</summary>
    public static void ServeOnce(string name, Action<Stream> answer)
    {
        using var pipe = Open(name);
        using var soon = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            pipe.WaitForConnectionAsync(soon.Token).GetAwaiter().GetResult();
            Serve(pipe, answer);
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>
    /// The open app for a command, or null when it is closed. Who holds the lock is the app that is just starting, and
    /// answers soon, or another command that is done soon.
    /// </summary>
    public static NamedPipeClientStream? ReachOrWait()
    {
        for (var time = System.Diagnostics.Stopwatch.StartNew(); ;)
        {
            if (Reach(TimeSpan.FromMilliseconds(1)) is { } pipe)
                return pipe;
            if (!IsLocked() || time.Elapsed > TimeSpan.FromSeconds(20))
                return null;
            Thread.Sleep(20);
        }
    }

    private static bool IsLocked()
    {
        try
        {
            using var probe = new FileStream(LockFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ex is IOException and not (FileNotFoundException or DirectoryNotFoundException);
        }
    }

    /// <summary>The open app, or null when none answers.</summary>
    public static NamedPipeClientStream? Reach(TimeSpan wait)
    {
        // On Windows .NET would only take an owner that is written the same way, and administrators have two.
        var pipe = new NamedPipeClientStream(".", PipeName(AppPaths.Data), PipeDirection.InOut, OperatingSystem.IsWindows() ? PipeOptions.None : PipeOptions.CurrentUserOnly);
        try
        {
            pipe.Connect(wait);
            if (!IsOurs(pipe))
                throw new UnauthorizedAccessException("Another user answers in the place of OddClipboard.");
            // Whoever started this one is in front. Without passing that on, Windows would not give the window the keyboard.
            if (OperatingSystem.IsWindows())
                AllowSetForegroundWindow(-1);
            return pipe;
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException)
        {
            pipe.Dispose();
            return null;
        }
    }

    static partial void CheckOwner(NamedPipeClientStream pipe, ref bool isOurs);

    /// <summary>Somebody else could have made a pipe with this name to read along.</summary>
    private static bool IsOurs(NamedPipeClientStream pipe)
    {
        bool isOurs = !OperatingSystem.IsWindows();
        CheckOwner(pipe, ref isOurs);
        return isOurs;
    }

    /// <summary>For the app itself, which has no terminal.</summary>
    public static bool Tell(params string[] command)
    {
        using var pipe = Reach(TimeSpan.FromSeconds(3));
        if (pipe is null)
            return false;
        try
        {
            using var io = new ConsoleIo();
            return Talk.Send(pipe, command, io) == ExitCode.Done;
        }
        catch (IOException)
        {
            return false;
        }
    }

    [System.Runtime.InteropServices.DllImport("user32")] private static extern bool AllowSetForegroundWindow(int process);
}
