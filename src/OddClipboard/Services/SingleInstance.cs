using System.IO;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;

namespace OddClipboard.Services;

/// <summary>What OddClipboard can be told from the command line, like "OddClipboard show".</summary>
internal enum AppCommand { Show, Plain, Settings, Pause, Resume, Forget, Quit, Started, Update }

/// <summary>
/// Only one OddClipboard runs for each user. Another one passes its command on and leaves. That is also how a desktop
/// without shortcuts for programs opens the window: a shortcut of its own runs "OddClipboard show".
/// </summary>
internal static class SingleInstance
{
    private static FileStream? _lock;
    private static CancellationTokenSource? _stop;

    // A copy with a data folder of its own, for tests, is another one.
    private static readonly Lazy<string> PipeName = new(() =>
        "OddClipboard-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Environment.UserName + "|" + AppPaths.Data)))[..24]);

    /// <summary>A locked file, because the system lets go of it whatever way the app ends.</summary>
    public static bool TryBecomeTheOne()
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                Directory.CreateDirectory(AppPaths.Data);
                _lock = new FileStream(Path.Combine(AppPaths.Data, "running.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                return true;
            }
            catch (IOException) when (attempt < 4)
            {
                Thread.Sleep(50); // an update that just ended the old one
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
        _stop?.Cancel();
        _lock?.Dispose();
        _lock = null;
    }

    public static void Listen(Action<AppCommand> told)
    {
        _stop = new CancellationTokenSource();
        _ = Task.Run(() => ListenAsync(told, _stop.Token));
    }

    private static async Task ListenAsync(Action<AppCommand> told, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                await using var pipe = new NamedPipeServerStream(PipeName.Value, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(stop).ConfigureAwait(false);
                // One byte is all that is ever sent, so nothing else can get in here.
                var one = new byte[1];
                using var soon = CancellationTokenSource.CreateLinkedTokenSource(stop);
                soon.CancelAfter(TimeSpan.FromSeconds(2));
                if (await pipe.ReadAsync(one, soon.Token).ConfigureAwait(false) == 1 && Enum.IsDefined((AppCommand)one[0]))
                    told((AppCommand)one[0]);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Warning("single-instance", ex.Message);
                await Task.Delay(500, CancellationToken.None).ConfigureAwait(false);
            }
        }
    }

    public static bool Tell(AppCommand command)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", PipeName.Value, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            pipe.Connect(2000);
            // Whoever started this one is in front. Without passing that on, Windows would not give the window the keyboard.
            if (OperatingSystem.IsWindows())
                AllowSetForegroundWindow(-1);
            pipe.WriteByte((byte)command);
            pipe.Flush();
            return true;
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("OddClipboard is running, but did not answer.");
            return false;
        }
    }

    [System.Runtime.InteropServices.DllImport("user32")] private static extern bool AllowSetForegroundWindow(int process);

    /// <summary>The first word that is a command, also with - or / in front.</summary>
    internal static AppCommand? FromArguments(IEnumerable<string> arguments)
    {
        foreach (var argument in arguments)
            switch (argument.TrimStart('-', '/').ToLowerInvariant())
            {
                case "show" or "open": return AppCommand.Show;
                case "plain": return AppCommand.Plain;
                case "settings": return AppCommand.Settings;
                case "pause": return AppCommand.Pause;
                case "resume": return AppCommand.Resume;
                case "forget": return AppCommand.Forget;
                case "update": return AppCommand.Update;
                case "quit" or "exit": return AppCommand.Quit;
            }
        return null;
    }
}
