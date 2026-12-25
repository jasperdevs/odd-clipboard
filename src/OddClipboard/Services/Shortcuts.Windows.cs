using System.Windows.Interop;
using OddSnap.Native;
using OddSnap.Services;

namespace OddClipboard.Services;

/// <summary>
/// Windows holds many shortcuts with the Windows key itself, Win+V among them. For those OddSnap's key hook exchanges the
/// key for one that no keyboard has and that is registered here. The rest then works as for every other shortcut: the
/// window may come to the front, and letting go of the Windows key does not open Start.
/// </summary>
internal sealed partial class Shortcuts
{
    private const int FirstId = 9301;
    private static readonly uint[] StandInKeys = [0x97, 0x98, 0x99, 0x9A, 0x9B, 0x9C];

    private readonly Dictionary<string, (int Id, Action Pressed, (uint, uint)? Exchanged)> _taken = [];
    private readonly System.Collections.Concurrent.ConcurrentDictionary<(uint Modifiers, uint Key), uint> _exchange = new();
    private WindowsShortcutHook? _hook;
    private int _next = FirstId;

    public Shortcuts() => ComponentDispatcher.ThreadPreprocessMessage += Message;

    private bool Take(string name, uint modifiers, uint key, Action pressed)
    {
        int id = _next++;
        if (User32.RegisterHotKey(IntPtr.Zero, id, modifiers | User32.MOD_NOREPEAT, key))
        {
            _taken[name] = (id, pressed, null);
            return true;
        }

        if ((modifiers & User32.MOD_WIN) == 0)
            return false;
        _hook ??= WindowsShortcutHook.Install((held, pressedKey) =>
        {
            if (!_exchange.TryGetValue((held, pressedKey), out uint standIn))
                return false;
            User32.PressKey(standIn);
            return true;
        });
        if (_hook is null)
            return false;
        foreach (uint standIn in StandInKeys)
        {
            if (!User32.RegisterHotKey(IntPtr.Zero, id, modifiers | User32.MOD_NOREPEAT, standIn))
                continue;
            _exchange[(modifiers, key)] = standIn;
            _taken[name] = (id, pressed, (modifiers, key));
            return true;
        }

        return false;
    }

    private void Remove(string name)
    {
        if (!_taken.Remove(name, out var old))
            return;
        User32.UnregisterHotKey(IntPtr.Zero, old.Id);
        if (old.Exchanged is { } keys)
            _exchange.TryRemove(keys, out _);
        if (_exchange.IsEmpty)
        {
            // The hook sees every key, so it is only there while a shortcut needs it.
            _hook?.Dispose();
            _hook = null;
        }
    }

    private void Message(ref MSG message, ref bool handled)
    {
        const int hotkey = 0x0312;
        if (message.message != hotkey)
            return;
        int id = (int)message.wParam;
        if (_taken.Values.FirstOrDefault(one => one.Id == id).Pressed is { } pressed)
        {
            handled = true;
            pressed();
        }
    }

    public void Dispose()
    {
        ComponentDispatcher.ThreadPreprocessMessage -= Message;
        foreach (var name in _taken.Keys.ToArray())
            Remove(name);
    }
}
