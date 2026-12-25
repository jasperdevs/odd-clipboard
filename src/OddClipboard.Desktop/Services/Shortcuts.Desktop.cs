using Avalonia.Threading;
using OddSnap.Toolkit;

namespace OddClipboard.Services;

/// <summary>With what OddSnap has for each system: Carbon on macOS, X11, and what the desktop offers on Wayland.</summary>
internal sealed partial class Shortcuts
{
    private readonly Dictionary<string, IDisposable> _taken = [];

    private bool Take(string name, uint modifiers, uint key, Action pressed)
    {
        if (OddSnap.Toolkit.Desktop.Current.RegisterHotkey(modifiers, key, () => Dispatcher.UIThread.Post(pressed), name) is not { } taken)
            return false;
        _taken[name] = taken;
        return true;
    }

    private void Remove(string name)
    {
        if (_taken.Remove(name, out var old))
            old.Dispose();
    }

    public void Dispose()
    {
        foreach (var name in _taken.Keys.ToArray())
            Remove(name);
    }
}
