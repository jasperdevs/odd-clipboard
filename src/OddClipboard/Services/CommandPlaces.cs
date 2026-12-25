using System.Diagnostics;
using System.IO;
using OddClipboard.Commands;
using OddClipboard.Platform;

namespace OddClipboard.Services;

/// <summary>"oddclipboard list" and the others: in the open app, or here while it is closed.</summary>
internal static class CommandHost
{
    /// <summary>What the command of Windows starts while the app is closed, with the name of a pipe.</summary>
    public const string ServeArgument = "--serve";

    public static int Run(string[] arguments)
    {
        using var io = new ConsoleIo();
        if (CommandLine.NeedsPlace(arguments) && SingleInstance.ReachOrWait() is { } pipe)
            using (pipe)
            {
                try
                {
                    return Talk.Send(pipe, arguments, io);
                }
                catch (TerminalGoneException)
                {
                    return ExitCode.Failed;
                }
                catch (IOException)
                {
                    io.Note("oddclipboard: OddClipboard stopped answering.");
                    return ExitCode.Failed;
                }
                catch (CommandProblem problem)
                {
                    io.Note(problem.Message);
                    return problem.Code;
                }
            }

        using var place = new ClosedPlace();
        try
        {
            return CommandLine.Run(arguments, io, place);
        }
        catch (TerminalGoneException)
        {
            return ExitCode.Failed; // "oddclipboard list | head" ends like this
        }
    }

    public static int Serve(string name)
    {
        SingleInstance.ServeOnce(name, pipe =>
        {
            using var place = new ClosedPlace();
            Talk.Answer(pipe, (words, io) => CommandLine.Run(words, io, place));
        });
        return 0;
    }

    internal static string News() => string.Join("\n", ReleaseNotes.Load(AppInfo.Version).Select(note => note.IsHeading ? note.Text : "- " + (note.Label.Length > 0 ? note.Label + " " : "") + note.Text));

    internal static Velopack.UpdateInfo? FindUpdate()
    {
        if (!Updates.CanInstall)
            throw new CommandProblem("This copy can't update itself. Get the newest one from " + AppInfo.Website);
        try
        {
            return Updates.FindAsync().GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            Log.Warning("updates", ex.Message);
            throw new CommandProblem("OddClipboard couldn't reach GitHub. Try again later.");
        }
    }
}

/// <summary>The app is not running, so the command does it alone. It holds the place of the app for as long as it changes something.</summary>
internal sealed class ClosedPlace : ICommandPlace, IDisposable
{
    private readonly Lazy<SettingsFile> _settings = new(() =>
    {
        var file = new SettingsFile(AppPaths.SettingsFile);
        file.Load();
        if (!file.Current.IsSetUp && file.Current.OpenKey == 0)
            (file.Current.OpenModifiers, file.Current.OpenKey) = Shortcuts.Usual;
        return file;
    });

    private History? _history;
    private IClipboard? _clipboard;
    private Velopack.UpdateInfo? _update;
    private bool _changes;

    public bool IsOpen => false;
    public string Version => AppInfo.Version;
    public string DataFolder => AppPaths.Data;
    public string LogFolder => Log.Folder;
    public string News => CommandHost.News();
    public SettingsFile Settings => _settings.Value;
    public string? Problem => null;

    public History History(bool toChange)
    {
        if (_history is not null && (_changes || !toChange))
            return _history;
        _history?.Dispose();
        _history = null;
        if (toChange && !(_changes = SingleInstance.TryBecomeTheOne(TimeSpan.FromSeconds(5))))
            throw new CommandProblem("OddClipboard is starting. Try again in a moment.");
        bool isThere = File.Exists(Path.Combine(AppPaths.Data, "history.db"));
        if (!toChange && !isThere)
            return _history = OddClipboard.History.InMemory();
        var keys = Systems.OpenKeyStore(AppPaths.Data);
        // Looked at first. Opened to change it, one that can't be read would be put aside for a new one, and that is for the app to say.
        var read = isThere ? OddClipboard.History.OpenToRead(AppPaths.Data, keys) : null;
        if (isThere && read is null)
            throw new CommandProblem("The history can't be opened here. Its key is missing, or the file is damaged. Start OddClipboard to see more.");
        if (!toChange)
            return _history = read!;
        read?.Dispose();
        var history = OddClipboard.History.Open(AppPaths.Data, keys);
        if (history.Start == HistoryStart.OnlyInMemory)
        {
            string why = history.HasNoKey ? "This system didn't give OddClipboard a key for the history." : $"OddClipboard can't write to {AppPaths.Data}.";
            history.Dispose();
            throw new CommandProblem(why);
        }

        Exception? problem = null;
        history.SaveFailed += ex => problem = ex;
        history.DeleteFailed += ex => problem = ex;
        _check = () => problem;
        return _history = history;
    }

    private Func<Exception?> _check = () => null;

    public void CheckSaved()
    {
        if (_check() is { } problem)
            throw new CommandProblem("That couldn't be saved: " + problem.Message);
    }

    /// <summary>On Linux what is copied is gone with the program that copied it.</summary>
    public IClipboard? Clipboard => OperatingSystem.IsLinux() && !Systems.UsesStandIn ? null : _clipboard ??= Systems.OpenClipboard();

    public PasteResult Paste(Func<Pasting, PasteTarget, PasteResult> paste) => throw new InvalidOperationException("Only the open app pastes.");
    public void PasteInTurn(IReadOnlyList<long> ids) => throw new InvalidOperationException("Only the open app pastes.");
    public FolderSync? Sync => null;
    public IReadOnlyList<string> TakeSettings(string? changed) => [.. new[] { StartEntry.TrySet(Settings.Current.StartWithSystem), TerminalCommand.TrySet(Settings.Current.CommandInTerminal, changed == nameof(OddClipboard.Settings.CommandInTerminal)) }.OfType<string>()];

    public void Start()
    {
        if (StartEntry.Program is not { Length: > 0 } program)
            throw new CommandProblem("OddClipboard doesn't know where it is.");
        try
        {
            // It goes on when the terminal closes, and writes nothing into it.
            var start = OperatingSystem.IsWindows() ? new ProcessStartInfo(program, [StartEntry.BackgroundArgument])
                : new ProcessStartInfo("/bin/sh", ["-c", "if command -v setsid >/dev/null 2>&1; then setsid \"$0\" \"$1\" </dev/null >/dev/null 2>&1 & else nohup \"$0\" \"$1\" </dev/null >/dev/null 2>&1 & fi", program, StartEntry.BackgroundArgument]);
            (start.UseShellExecute, start.CreateNoWindow) = (false, true);
            using var _ = Process.Start(start);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException)
        {
            throw new CommandProblem("OddClipboard couldn't start: " + ex.Message);
        }

        for (var time = Stopwatch.StartNew(); time.Elapsed.TotalSeconds < 20; Thread.Sleep(50))
            if (SingleInstance.Reach(TimeSpan.FromMilliseconds(100)) is { } pipe)
            {
                // It is asked something, so that it is really there.
                using (pipe)
                    Talk.Send(pipe, ["log"], new NoIo());
                return;
            }

        throw new CommandProblem("OddClipboard was started, but doesn't answer. Its log is in " + Log.Folder);
    }

    private void StartAndTell(params string[] command)
    {
        Start();
        if (!SingleInstance.Tell(command))
            throw new CommandProblem("OddClipboard was started, but doesn't answer.");
    }

    public void Show() => StartAndTell("open");
    public void ShowSettings(string? page) => StartAndTell("open", page ?? "settings");
    public void Quit() { }
    public void Open(string address) => AppInfo.Open(address);
    public string? FindUpdate() => (_update = CommandHost.FindUpdate())?.TargetFullRelease.Version.ToString();

    public void InstallUpdate()
    {
        try
        {
            Updates.InstallAsync(_update!, _ => { }, () => { }, restart: false).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            Log.Error("updates.install", ex);
            throw new CommandProblem("The update didn't work: " + ex.Message);
        }
    }

    public void Dispose()
    {
        _history?.Dispose();
        _clipboard?.Dispose();
        if (_changes)
            SingleInstance.Release();
        if (_check() is { } problem)
            Log.Error("commands.history", problem);
    }

    private sealed class NoIo : ICommandIo
    {
        public string Folder => AppPaths.Data;
        public bool ShowsOutput => false;
        public bool HasInput => false;
        public bool CanAsk => false;
        public void Write(ReadOnlySpan<byte> bytes) { }
        public void Note(string line) { }
        public bool Ask(string question) => false;
        public byte[] ReadInput(long most) => [];
    }
}

/// <summary>The app is running, and a command came in through the pipe. Used on a thread of its own.</summary>
internal sealed class OpenPlace(Running running) : ICommandPlace
{
    private Velopack.UpdateInfo? _update;

    /// <summary>What ends the app waits until the answer was sent.</summary>
    private Action? _afterwards;

    public static void Answer(Running running, Stream pipe)
    {
        var place = new OpenPlace(running);
        try
        {
            Talk.Answer(pipe, (words, io) =>
            {
                try
                {
                    return CommandLine.Run(words, io, place);
                }
                catch (Exception ex) when (ex is not TerminalGoneException)
                {
                    Log.Error("commands", ex);
                    io.Note("oddclipboard: That didn't work: " + ex.Message);
                    return ExitCode.Failed;
                }
            });
        }
        finally
        {
            place._afterwards?.Invoke();
            running.OnWindowsSoon(running.RestSoon); // a search leaves things in memory that nobody needs soon
        }
    }

    public bool IsOpen => true;
    public string Version => AppInfo.Version;
    public string DataFolder => AppPaths.Data;
    public string LogFolder => Log.Folder;
    public string News => CommandHost.News();
    public SettingsFile Settings => running.Settings;
    public History History(bool toChange) => running.History;
    public IClipboard Clipboard => running.Keeper.Clipboard;
    public string? Problem => running.Keeper.Clipboard.Problem;

    public PasteResult Paste(Func<Pasting, PasteTarget, PasteResult> paste) => paste(running.Pasting, running.OnWindowsNow(running.Paster.FindTarget));
    public void PasteInTurn(IReadOnlyList<long> ids)
    {
        if (!running.OnWindowsNow(() => running.Queue.Start(ids)))
            throw new CommandProblem("Another app has Ctrl+V, or this desktop doesn't give it to apps.");
    }

    public FolderSync Sync => running.Sync;
    public IReadOnlyList<string> TakeSettings(string? changed) => running.OnWindowsNow(() => running.TakeSettings(changed));
    public void Show() => running.OnWindowsNow(() => running.ShowPicker());
    public void ShowSettings(string? page) => running.OnWindowsNow(() => { if (page is null) running.ShowSettings(); else running.ShowSettings(page); });
    public void Start() { }
    public void Quit()
    {
        SingleInstance.StopListening(); // the next command waits until it is closed, and is not half answered
        _afterwards = () => running.OnWindowsSoon(running.Quit);
    }
    public void Open(string address) => AppInfo.Open(address);

    public string? FindUpdate()
    {
        _update = CommandHost.FindUpdate();
        Log.Info("updates", _update is null ? "This is the newest version." : $"Installing {_update.TargetFullRelease.Version}.");
        return _update?.TargetFullRelease.Version.ToString();
    }

    public void InstallUpdate() => _afterwards = () => running.OnWindowsSoon(() => _ = running.InstallUpdateAsync(_update!));
}
