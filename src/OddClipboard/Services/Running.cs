using System.Windows;
using System.Windows.Threading;
using OddClipboard.Platform;
using OddClipboard.UI;
using OddSnap.Services;

namespace OddClipboard.Services;

/// <summary>OddClipboard while it runs: the clipboard, the history, the shortcuts, the icon and the windows, put together.</summary>
internal sealed partial class Running : IDisposable
{
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly DispatcherTimer _rest;
    private Tray? _tray;
    private PickerWindow? _picker;
    private SettingsWindow? _settingsWindow;
    private bool _isDisposed;
    private bool _toldAboutSaving;

    /// <summary>The one that runs. Null in tests, which make the windows from parts of their own.</summary>
    public static Running? Current { get; private set; }

    public SettingsFile Settings { get; }
    public History History { get; }
    public Keeper Keeper { get; }
    public IPaster Paster { get; }
    public Pasting Pasting { get; }
    public Shortcuts Shortcuts { get; } = new();
    public PictureReader Pictures { get; }
    public PasteQueue Queue { get; }
    public FolderSync Sync { get; }

    private Running(SettingsFile settings, History history, IClipboard clipboard, IPaster paster)
    {
        (Settings, History, Paster) = (settings, history, paster);
        Pasting = new Pasting(clipboard, Paster, History, settings);
        Keeper = new Keeper(clipboard, History, settings);
        Queue = new PasteQueue(this);
        Sync = new FolderSync(History, settings);
        Pictures = new PictureReader(History, () => settings.Current.ReadPictures);
        _rest = new DispatcherTimer(DispatcherPriority.Background, _dispatcher) { Interval = TimeSpan.FromSeconds(8) };
        _rest.Tick += (_, _) => Rest();
    }

    /// <summary>For tests: the parts, without an icon, shortcuts or a place on the disk.</summary>
    internal static Running WithoutSystem(SettingsFile settings, History history, IClipboard clipboard, IPaster paster) => new(settings, history, clipboard, paster);

    public static Running Start(bool byHand)
    {
        var settings = new SettingsFile(AppPaths.SettingsFile);
        settings.Load();
        if (!settings.Current.IsSetUp && settings.Current.OpenKey == 0)
            (settings.Current.OpenModifiers, settings.Current.OpenKey) = Shortcuts.Usual;
        OddSnap.App.ApplyLook(settings.Current.Language, settings.Current.UiScale);
        OddSnap.UI.Motion.Disabled = !settings.Current.Animations;
        OddSnap.App.FollowTheme();

        StartTimes.Reached("look");
        var clipboard = Systems.OpenClipboard();
        var running = Current = new Running(settings, History.Open(AppPaths.Data, Systems.OpenKeyStore(AppPaths.Data)), clipboard, Systems.OpenPaster(clipboard, settings));
        StartTimes.Reached("history");
        running.Begin(byHand);
        return running;
    }

    private void Begin(bool byHand)
    {
        Log.Info("start", $"{AppInfo.Name} {AppInfo.Version}, history {History.Start}, key {History.KeyPlace}");
        Keeper.Failed += problem => Log.Error("keeper", problem);
        Keeper.Troubled += problem => OnWindows(() => CantSee(problem));
        History.SaveFailed += problem => OnWindows(() => SavingFailed(problem));
        History.DeleteFailed += problem => OnWindows(() => DeletingFailed(problem));
        Keeper.Recorder.Done += (result, _) =>
        {
            if (Measures)
                Log.Info("copy", result.ToString());
            if (result is Recorded.TooLarge)
                Log.Info("copy", "Too large to keep.");
        };
        Settings.Changed += () => OnWindows(SettingsChanged);
        Keeper.Start();
        PickerWindow.ForgetDragged();
        History.Changed += SnippetsChanged;

        _tray = new Tray(this);
        SingleInstance.Listen(pipe => OpenPlace.Answer(this, pipe));
        var missing = TakeShortcuts();
        AddToMenu();
        StartTimes.Reached("shortcut");
        if (!OperatingSystem.IsWindows()) // Setup does that there
            Task.Run(() => TerminalCommand.TrySet(Settings.Current.CommandInTerminal));

        if (!Settings.Current.IsSetUp)
            ShowSetup();
        // Desktops on Wayland that have none for programs say so in the settings.
        else if (missing.Count > 0 && !(OperatingSystem.IsLinux() && Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is { Length: > 0 }))
            MessageWindow.Show(missing.Contains(Shortcuts.Show) ? "Another app has your shortcut" : LocalizationService.Format("Another app has {0}", KeysOf(missing[0])),
                missing.Contains(Shortcuts.Show) ? "It does not open OddClipboard now. Choose other keys in the settings." : "It does nothing in OddClipboard now. Choose other keys in the settings.", "Settings", () => ShowSettings());
        else if (byHand)
            _tray.Say(LocalizationService.Translate("OddClipboard is running"), ShortcutHint());

        if (History.Start is HistoryStart.StartedOver)
            MessageWindow.Show("Your old history couldn't be opened", "Its key is gone or the file is damaged. It was put aside, and OddClipboard starts with a new one.", "Show it", () => AppInfo.Open(AppPaths.Data));
        else if (History.Start is HistoryStart.OnlyInMemory)
        {
            if (History.HasNoKey)
                MessageWindow.Show("Your copies are not saved this time", OperatingSystem.IsWindows() ? "Windows didn't give OddClipboard the key of your history. Copies stay until you close it."
                    : OperatingSystem.IsMacOS() ? "Your keychain didn't give OddClipboard the key of your history. Copies stay until you close it." : "Your keyring didn't give OddClipboard the key of your history. Copies stay until you close it.");
            else
                MessageWindow.Show("Your copies are not saved this time", "OddClipboard can't write to its folder. Copies stay until you close it.", "Open the folder", () => AppInfo.Open(AppPaths.Data));
        }

        History.Changed += Pictures.Look;
        Settings.Changed += Pictures.Look;
        Pictures.Look(); // those that OddClipboard was closed too early for
        ShowNews();
        Log.Info("start", $"Ready after {StartTimes.Now:0} ms{StartTimes.All}");
        _dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => (_picker ??= new PickerWindow(this)).Prepare()); // the app is there before its window
        _ = LookForUpdatesNowAndThen();
        RestSoon();
    }

    /// <summary>Set by scripts/*/try.*, which measure the packages.</summary>
    private static bool Measures { get; } = Environment.GetEnvironmentVariable("ODDCLIPBOARD_MEASURE") is { Length: > 0 };

    partial void AddToMenu();

    private void OnWindows(Action work)
    {
        if (!_isDisposed)
            _dispatcher.BeginInvoke(() =>
            {
                if (!_isDisposed)
                    work();
            });
    }

    /// <summary>For commands, which wait for the answer on a thread of their own.</summary>
    internal T OnWindowsNow<T>(Func<T> work) => _dispatcher.Invoke(work);
    internal void OnWindowsNow(Action work) => _dispatcher.Invoke(work);
    internal void OnWindowsSoon(Action work) => OnWindows(work);

    /// <summary>After settings came from somewhere else than the settings window. Returns what the system did not take.</summary>
    internal IReadOnlyList<string> TakeSettings(string? changed = null)
    {
        var chosen = Settings.Current;
        var problems = TakeShortcuts().Select(name => LocalizationService.Format("Another app has {0}. Choose another one.", KeysOf(name))).ToList();
        problems.AddRange(new[] { StartEntry.TrySet(chosen.StartWithSystem), TerminalCommand.TrySet(chosen.CommandInTerminal, changed == nameof(OddClipboard.Settings.CommandInTerminal)) }.OfType<string>());
        _settingsWindow?.ShowAgain();
        return problems;
    }

    public string ShortcutHint() => Settings.Current.OpenKey == 0
        ? LocalizationService.Translate("Click the icon to see everything you copied.")
        : LocalizationService.Format("Press {0} to see everything you copied.", OddSnap.Helpers.HotkeyFormatter.Format(Settings.Current.OpenModifiers, Settings.Current.OpenKey));

    // Windows

    /// <summary>Opens the window, or closes it when it is open: the same shortcut does both.</summary>
    /// <param name="byKeys">With the shortcut, and not from the menu or a command.</param>
    public void ShowPicker(bool byKeys = false)
    {
        var time = System.Diagnostics.Stopwatch.StartNew();
        var picker = _picker ??= new PickerWindow(this);
        if (picker.IsVisible)
        {
            if (!byKeys || !picker.CycleNext())
                picker.Dismiss();
            return;
        }

        var target = Paster.FindTarget();
        long found = time.ElapsedMilliseconds;
        picker.Open(target);
        if (byKeys)
            picker.WatchKeys();
        if (Measures) // after it was drawn
            _dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () => Log.Info("window", $"Open after {time.ElapsedMilliseconds} ms, {found} of them for the text cursor"));
    }

    /// <summary>The list again, with this copy chosen.</summary>
    public void ShowPickerAt(PasteTarget target, long id, History.Former? former)
    {
        var picker = _picker ??= new PickerWindow(this);
        if (!picker.IsVisible)
            picker.OpenAt(target, id, former);
    }

    public void ShowSettings(string? page = null)
    {
        _picker?.Dismiss();
        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(this);
            _settingsWindow.Closed += (_, _) =>
            {
                _settingsWindow = null;
                RestSoon();
            };
            _settingsWindow.Show();
        }

        if (_settingsWindow.WindowState == WindowState.Minimized)
            _settingsWindow.WindowState = WindowState.Normal;
        _settingsWindow.Activate();
        if (page is not null)
            _settingsWindow.OpenPage(page);
    }

    private void ShowSetup()
    {
        var setup = new SetupWindow(this);
        setup.Closed += (_, _) => RestSoon();
        setup.Show();
        setup.Activate();
    }

    private void ShowNews()
    {
        string? before = Settings.Current.LastVersion;
        if (before == AppInfo.Version)
            return;
        Settings.Change(all => all.LastVersion = AppInfo.Version);
        if (before is not null && Settings.Current.ShowNews && ReleaseNotes.Load(AppInfo.Version) is { Count: > 0 } notes)
            new WhatsNewWindow(notes, () => Settings.Change(all => all.ShowNews = false)).Show();
    }

    // What the menu and the shortcuts do

    private void PastePlain()
    {
        var target = Paster.FindTarget();
        Task.Run(() => Pasting.PastePlainNow(target));
    }

    private void PastePrevious()
    {
        var target = Paster.FindTarget();
        Task.Run(() => Pasting.PastePrevious(target));
    }

    /// <summary>The shortcut of a snippet. One with blanks asks for them first.</summary>
    private void PasteSnippet(long id)
    {
        var target = Paster.FindTarget();
        void Paste(IReadOnlyDictionary<string, string>? answers) => Task.Run(() =>
        {
            if (Pasting.Paste([id], EnterDoes.Paste, target, answers: answers) == PasteResult.OnlyCopied)
                OnWindows(() => MessageWindow.Show("It is on the clipboard", LocalizationService.Format("Press {0} where you want it.", OddSnap.Helpers.HotkeyFormatter.Shown("Ctrl+V"))));
        });
        if (Pasting.Blanks([id]) is { Count: > 0 } blanks)
            new BlanksWindow(History.Find(id)?.Title ?? LocalizationService.Translate("Fill in"), blanks, Paste).Show();
        else
            Paste(null);
    }

    public void Pause(TimeSpan? time)
    {
        Settings.Change(all => (all.IsPaused, all.PausedUntil) = (true, time is { } length ? DateTime.UtcNow + length : null));
    }

    public void Resume() => Settings.Change(all => (all.IsPaused, all.PausedUntil) = (false, null));

    public void ForgetNewest()
    {
        if (History.ForgetNewest())
            MessageWindow.Show("Forgotten", "The last copy is gone from the history.");
    }

    public void Quit() => Application.Current.Shutdown();

    /// <summary>Tries the shortcuts again. Returns the names of those that another program has.</summary>
    public IReadOnlyList<string> TakeShortcuts()
    {
        var chosen = Settings.Current;
        var missing = new List<string>();
        if (!Shortcuts.Set(Shortcuts.Show, chosen.OpenModifiers, chosen.OpenKey, () => ShowPicker(byKeys: true)))
            missing.Add(Shortcuts.Show);
        if (!Shortcuts.Set(Shortcuts.Plain, chosen.PlainModifiers, chosen.PlainKey, PastePlain))
            missing.Add(Shortcuts.Plain);
        if (!Shortcuts.Set(Shortcuts.Previous, chosen.PreviousModifiers, chosen.PreviousKey, PastePrevious))
            missing.Add(Shortcuts.Previous);
        missing.AddRange(TakeSnippetKeys(again: true));
        foreach (var name in missing)
            Log.Warning("shortcuts", $"Another app has the shortcut for {name}.");
        return missing;
    }

    private const string OfSnippet = "snippet ";
    private Dictionary<long, (uint, uint)>? _snippetKeys;

    /// <summary>Only when one is another than before, because each copy says that the history changed.</summary>
    private List<string> TakeSnippetKeys(bool again = false)
    {
        var wanted = History.Entries.Where(entry => entry is { IsSnippet: true, Key: not 0 }).ToDictionary(entry => entry.Id, entry => (entry.KeyModifiers, entry.Key));
        var missing = new List<string>();
        if (!again && _snippetKeys is { } before && before.Count == wanted.Count && wanted.All(one => before.TryGetValue(one.Key, out var keys) && keys == one.Value))
            return missing;
        foreach (long id in (_snippetKeys ?? []).Keys)
            Shortcuts.Remove(OfSnippet + id);
        foreach (var (id, (modifiers, key)) in wanted)
            if (!Shortcuts.Set(OfSnippet + id, modifiers, key, () => PasteSnippet(id)))
                missing.Add(OfSnippet + id);
        _snippetKeys = wanted;
        return missing;
    }

    private int _snippetsChanged;

    private void SnippetsChanged()
    {
        if (Interlocked.Exchange(ref _snippetsChanged, 1) == 0)
            OnWindows(() =>
            {
                Volatile.Write(ref _snippetsChanged, 0);
                TakeSnippetKeys();
            });
    }

    /// <summary>The keys of what TakeShortcuts said is missing.</summary>
    private string KeysOf(string name)
    {
        var chosen = Settings.Current;
        var (modifiers, key) = name == Shortcuts.Show ? (chosen.OpenModifiers, chosen.OpenKey) : name == Shortcuts.Plain ? (chosen.PlainModifiers, chosen.PlainKey)
            : name == Shortcuts.Previous ? (chosen.PreviousModifiers, chosen.PreviousKey)
            : long.TryParse(name.AsSpan(OfSnippet.Length), out long id) && History.Find(id) is { } snippet ? (snippet.KeyModifiers, snippet.Key) : (0, 0);
        return OddSnap.Helpers.HotkeyFormatter.Format(modifiers, key);
    }

    private void SettingsChanged()
    {
        if (OddSnap.UI.UiScale.Current != Settings.Current.UiScale)
            OddSnap.UI.UiScale.Set(Settings.Current.UiScale);
        OddSnap.UI.Motion.Disabled = !Settings.Current.Animations;
        _tray?.Refresh();
    }

    private void SavingFailed(Exception problem)
    {
        Log.Error("history.save", problem);
        if (_toldAboutSaving)
            return;
        _toldAboutSaving = true; // once is enough, a full disk stays full
        MessageWindow.Show("Your copies can't be saved", problem.Message + "\n" + LocalizationService.Translate("They stay until you close OddClipboard."));
    }

    private void DeletingFailed(Exception problem)
    {
        Log.Error("history.delete", problem);
        MessageWindow.Show("That couldn't be deleted", problem.Message + "\n" + LocalizationService.Translate("It is still in your history. Try again in a moment."));
    }

    private void CantSee(string problem)
    {
        Log.Warning("clipboard", problem);
        // On some desktops it is always like that, and once is enough. The window goes on saying it.
        if (Settings.Current.ToldProblem == problem)
            return;
        Settings.Change(all => all.ToldProblem = problem);
        MessageWindow.Show("Not every copy can be kept", problem);
    }

    // Updates

    private Velopack.UpdateInfo? _update;

    private async Task LookForUpdatesNowAndThen()
    {
        if (Systems.UsesStandIn)
            return;
        await Task.Delay(TimeSpan.FromMinutes(1));
        while (!_isDisposed)
        {
            if (Settings.Current.LookForUpdates && _update is null)
            {
                try
                {
                    if (await Updates.FindAsync() is { } update)
                    {
                        _update = update;
                        MessageWindow.Show(LocalizationService.Format("OddClipboard {0} is here", update.TargetFullRelease.Version), Settings.Current.ClearOnExit ? "It takes a moment. OddClipboard closes for it, so your history is deleted as you chose." : "It takes a moment, and your history stays.", "Update", () => _ = InstallUpdateAsync(update));
                    }
                }
                catch (Exception ex)
                {
                    Log.Warning("updates", ex.Message); // offline, most of the time
                }
            }

            await Task.Delay(TimeSpan.FromHours(24));
        }
    }

    public async Task InstallUpdateAsync(Velopack.UpdateInfo update, Action<int>? progress = null)
    {
        try
        {
            await Updates.InstallAsync(update, progress ?? (_ => { }), () => OnWindows(Quit));
        }
        catch (Exception ex)
        {
            Log.Error("updates.install", ex);
            MessageWindow.Show("The update didn't work", ex.Message, "Open the downloads", () => AppInfo.Open(AppInfo.Repository + "/releases/latest"));
        }
    }

    // Memory

    /// <summary>After a window was closed, everything it needed goes back to the system.</summary>
    public void RestSoon()
    {
        _rest.Stop();
        _rest.Start();
    }

    private void Rest()
    {
        if (Application.Current.Windows.Cast<Window>().Any(window => window.IsVisible && window.IsActive))
            return; // tried again in a moment
        _rest.Stop();
        Task.Run(() =>
        {
            History.Rest();
            System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
            OddSnap.Native.ProcessMemory.TrimCurrentProcessWorkingSet();
        });
    }

    public void Dispose()
    {
        if (_isDisposed)
            return;
        _isDisposed = true;
        _rest.Stop();
        Queue.Stop();
        Sync.Dispose();
        PickerWindow.ForgetDragged();
        Shortcuts.Dispose();
        Pictures.Dispose();
        _tray?.Dispose();
        Keeper.Dispose();
        (Paster as IDisposable)?.Dispose();
        Current = null;
    }
}
