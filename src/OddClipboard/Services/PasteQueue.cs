using OddClipboard.Platform;
using OddClipboard.UI;
using OddSnap.Helpers;
using OddSnap.Services;

namespace OddClipboard.Services;

/// <summary>
/// Several copies that go into several places: each Ctrl+V pastes the next one. OddClipboard has Ctrl+V for as long as that
/// lasts, and a small window says how many are left.
/// </summary>
internal sealed class PasteQueue(Running running)
{
    private const string Name = "queue";
    private readonly Queue<long> _left = new();
    private MessageWindow? _window;
    private bool _pastes;

    public int Left => _left.Count;

    /// <returns>False when the system does not give Ctrl+V to a program.</returns>
    public bool Start(IReadOnlyList<long> ids)
    {
        Stop();
        foreach (long id in ids)
            _left.Enqueue(id);
        if (_left.Count == 0 || !Take())
        {
            _left.Clear();
            return false;
        }

        Show();
        return true;
    }

    public void Stop()
    {
        _left.Clear();
        running.Shortcuts.Remove(Name);
        (var window, _window) = (_window, null);
        window?.Close();
    }

    private bool Take() => running.Shortcuts.Set(Name, Shortcuts.Control, Shortcuts.V, Next);

    /// <summary>Ctrl+V was pressed. The program in front must get one of its own, so for that moment it is not taken.</summary>
    internal async void Next()
    {
        if (_pastes || !_left.TryPeek(out long id))
            return;
        _pastes = true;
        try
        {
            running.Shortcuts.Remove(Name);
            var target = running.Paster.FindTarget();
            var result = await Task.Run(() => running.Pasting.Paste([id], running.Settings.Current.Enter == EnterDoes.PastePlain ? EnterDoes.PastePlain : EnterDoes.Paste, target));
            if (_left.Count > 0 && result != PasteResult.OnlyCopied)
                _left.Dequeue(); // one that is gone from the history is left out
            // The program below reads the clipboard only now, and sees the Ctrl+V after that.
            await Task.Delay(60);
        }
        catch (Exception ex)
        {
            Log.Error("queue", ex);
            _left.Clear();
        }
        finally
        {
            _pastes = false;
        }

        if (_left.Count == 0 || !Take())
            Stop();
        else
            Show();
    }

    private void Show()
    {
        string title = Parts.Count(_left.Count, "1 copy left", "{0} copies left");
        string next = running.History.Find(_left.Peek()) is { } entry ? EntryLook.TitleOf(entry) : "";
        string text = Parts.T("{0} pastes this next:", HotkeyFormatter.Shown("Ctrl+V")) + "\n" + TextRules.OneLine(next, 60);
        if (_window is null)
        {
            MessageWindow.MakeRoom();
            _window = new MessageWindow(title, text, "Stop", Stop, stays: true);
            _window.Closed += (_, _) =>
            {
                if (_window is not null)
                    Stop(); // closed with its cross
            };
            _window.Show();
        }
        else
            _window.Say(title, text);
    }
}
