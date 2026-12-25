using System.Threading.Channels;
using OddClipboard.Platform;

namespace OddClipboard;

/// <summary>
/// The part that runs all day: takes what the clipboard reports and gives it to the history. It works on a thread of its
/// own, so that a large picture never holds up the clipboard.
/// </summary>
public sealed class Keeper : IDisposable
{
    private readonly Channel<ClipSnapshot> _waiting = Channel.CreateUnbounded<ClipSnapshot>(new UnboundedChannelOptions { SingleReader = true });
    private readonly SettingsFile _settings;
    private readonly Timer _minute;
    private readonly Task _work;

    public Keeper(IClipboard clipboard, History history, SettingsFile settings)
    {
        Clipboard = clipboard;
        History = history;
        _settings = settings;
        Recorder = new Recorder(history, () => settings.Current);
        clipboard.Wants = Recorder.Wants;
        clipboard.Largest = settings.Current.LargestMegabytes * 1024L * 1024;
        _limits = settings.Current.Limits;
        settings.Changed += TakeSettings;
        clipboard.Copied += Take;
        _work = Task.Run(WorkAsync);
        _minute = new Timer(_ => Tidy(), null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));
    }

    public IClipboard Clipboard { get; }
    public History History { get; }
    public Recorder Recorder { get; }

    /// <summary>Something went wrong with one copy. The next one is tried all the same.</summary>
    public event Action<Exception>? Failed;

    /// <summary>From now on copies can't be seen, for this reason.</summary>
    public event Action<string>? Troubled;
    private string? _trouble;

    public void Start()
    {
        // The last time it may have been stopped without a chance to do this.
        if (_settings.Current.ClearOnExit)
            History.Clear(everywhere: false);
        Clipboard.Start();
        Tidy();
    }

    private void Take(ClipSnapshot snapshot) => _waiting.Writer.TryWrite(snapshot);
    private HistoryLimits? _limits;

    private void TakeSettings()
    {
        Clipboard.Largest = _settings.Current.LargestMegabytes * 1024L * 1024;
        // What a lower limit deletes goes now, as it was said, and not with the next copy.
        if (_settings.Current.Limits is var limits && limits != _limits)
        {
            _limits = limits;
            Task.Run(Tidy);
        }
    }

    private async Task WorkAsync()
    {
        await foreach (var snapshot in _waiting.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            try
            {
                if (snapshot.Failure is { } failure)
                    Failed?.Invoke(failure);
                Recorder.Add(snapshot);
            }
            catch (Exception ex)
            {
                Failed?.Invoke(ex);
            }
        }
    }

    /// <summary>What gets too old goes also while nothing is copied, and a pause ends by itself.</summary>
    internal void Tidy()
    {
        try
        {
            var chosen = _settings.Current;
            if (chosen is { IsPaused: true, IsPausedNow: false })
                _settings.Change(all => (all.IsPaused, all.PausedUntil) = (false, null));
            History.Trim(chosen.Limits, TimeSpan.FromMinutes(chosen.SecretMinutes));
            string? trouble = Clipboard.Problem;
            if (trouble is not null && trouble != _trouble)
                Troubled?.Invoke(trouble);
            _trouble = trouble;
        }
        catch (Exception ex)
        {
            Failed?.Invoke(ex);
        }
    }

    public void Dispose()
    {
        _minute.Dispose();
        _settings.Changed -= TakeSettings;
        Clipboard.Copied -= Take;
        Clipboard.Dispose();
        _waiting.Writer.TryComplete();
        _work.Wait(TimeSpan.FromSeconds(3));
        if (_settings.Current.ClearOnExit)
            History.Clear(everywhere: false);
        History.Dispose();
    }
}
