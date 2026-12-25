using System.Runtime.InteropServices;
using System.Text;

namespace OddClipboard.Platform.Linux;

/// <summary>Types a text key by key. Letters that the keyboard doesn't have get a key that means nothing yet, and give it back.</summary>
internal sealed unsafe partial class X11Clipboard
{
    /// <summary>On a connection of its own: a long text takes a while, and the clipboard has to answer in the meantime.</summary>
    internal bool Type(string text, PasteTarget target)
    {
        if (!Run(() => BringToFront(target)))
            return false;
        nint display = XOpenDisplay(null);
        if (display == 0)
            return false;
        var borrowed = new List<byte>();
        try
        {
            if (XTestQueryExtension(display, out _, out _, out _, out _) == 0)
                return false;
            Thread.Sleep(30);
            ReleaseModifiers(display);
            var keys = KeysOf(display, out var free);
            byte shift = XKeysymToKeycode(display, 0xFFE1);
            var letters = text.ReplaceLineEndings("\n").EnumerateRunes().Select(SymbolOf).ToList();
            for (int at = 0; at < letters.Count;)
            {
                // As many as there are free keys for. Programs need a moment to hear of new ones.
                var lent = new Dictionary<nint, byte>();
                int end = at;
                for (; end < letters.Count; end++)
                {
                    if (keys.ContainsKey(letters[end]) || lent.ContainsKey(letters[end]))
                        continue;
                    if (lent.Count == free.Count)
                        break;
                    lent[letters[end]] = free[lent.Count];
                }

                if (end == at)
                    return false; // every key of this keyboard has a meaning
                foreach (var (symbol, code) in lent)
                {
                    Give(display, code, symbol);
                    if (!borrowed.Contains(code))
                        borrowed.Add(code);
                }

                XSync(display, 0);
                if (lent.Count > 0)
                    Thread.Sleep(120);
                for (; at < end; at++)
                {
                    // Someone clicked elsewhere, and the rest must not land there.
                    if (target.Window != 0 && ActiveWindow(display) != target.Window)
                        return false;
                    var (code, needsShift) = lent.TryGetValue(letters[at], out byte own) ? (own, false) : keys[letters[at]];
                    if (needsShift)
                        XTestFakeKeyEvent(display, shift, 1, 0);
                    XTestFakeKeyEvent(display, code, 1, 0);
                    XTestFakeKeyEvent(display, code, 0, 0);
                    if (needsShift)
                        XTestFakeKeyEvent(display, shift, 0, 0);
                    XSync(display, 0);
                    Thread.Sleep(6);
                }

                if (lent.Count > 0)
                    Thread.Sleep(120); // before these keys get another meaning
            }

            return true;
        }
        finally
        {
            foreach (byte code in borrowed)
                Give(display, code, 0);
            XSync(display, 0);
            XCloseDisplay(display);
        }
    }

    /// <summary>What X calls a letter: the first 256 of Unicode have their own number, and the others a mark in front.</summary>
    internal static nint SymbolOf(Rune letter) => letter.Value switch
    {
        '\n' => 0xFF0D,
        '\t' => 0xFF09,
        (>= 0x20 and <= 0x7E) or (>= 0xA0 and <= 0xFF) => letter.Value,
        var other => 0x01000000 | other
    };

    /// <summary>The key of each letter, and whether Shift belongs to it. With a second layout chosen, all of them are borrowed.</summary>
    private static Dictionary<nint, (byte Code, bool Shift)> KeysOf(nint display, out List<byte> free)
    {
        var keys = new Dictionary<nint, (byte, bool)>();
        free = [];
        XDisplayKeycodes(display, out int first, out int last);
        nint* symbols = XGetKeyboardMapping(display, (byte)first, last - first + 1, out int each);
        if (symbols == null)
            return keys;
        var state = stackalloc byte[32];
        XkbGetState(display, 0x100, state);
        bool isFirstLayout = state[0] == 0;
        for (int code = first; code <= last; code++)
        {
            var own = new ReadOnlySpan<nint>(symbols + (code - first) * each, each);
            if (own.TrimStart((nint)0).IsEmpty)
            {
                free.Add((byte)code);
                continue;
            }

            for (int level = 0; level < Math.Min(2, each); level++)
                // Keys with a letter only have the small one now and then, and the large one follows from it. Borrow that one.
                if (own[level] != 0 && (isFirstLayout || own[level] is 0xFF0D or 0xFF09))
                    keys.TryAdd(own[level], ((byte)code, level == 1));
        }

        XFree((nint)symbols);
        return keys;
    }

    private static void Give(nint display, byte code, nint symbol)
    {
        var both = stackalloc nint[2] { symbol, symbol };
        XChangeKeyboardMapping(display, code, 2, both, 1);
    }

    [LibraryImport(X)] private static partial int XSync(nint display, int discard);
    [LibraryImport(X)] private static partial int XDisplayKeycodes(nint display, out int first, out int last);
    [LibraryImport(X)] private static partial nint* XGetKeyboardMapping(nint display, byte first, int count, out int each);
    [LibraryImport(X)] private static partial int XChangeKeyboardMapping(nint display, int first, int each, nint* symbols, int count);
    [LibraryImport(X)] private static partial int XkbGetState(nint display, uint device, byte* state);
}
