using System.Runtime.InteropServices;

namespace OddClipboard.Platform.Windows;

/// <summary>Finds the text cursor of the program in front, and presses Ctrl+V there.</summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
internal sealed unsafe class WindowsPaster : IPaster
{
    private const ushort Shift = 0x10, Control = 0x11, Alt = 0x12, LeftWindows = 0x5B, RightWindows = 0x5C, Insert = 0x2D, V = 0x56;

    // Terminals that take Ctrl+V for something else.
    private static readonly HashSet<string> ShiftInsert = new(StringComparer.OrdinalIgnoreCase) { "mintty.exe", "putty.exe", "kitty.exe", "pageant.exe" };
    private static readonly HashSet<string> ControlShiftV = new(StringComparer.OrdinalIgnoreCase) { "alacritty.exe", "wezterm-gui.exe", "Hyper.exe", "Tabby.exe" };

    /// <summary>Those with a window that has a title, as on the taskbar.</summary>
    public static IEnumerable<string> OpenApps()
    {
        foreach (var process in System.Diagnostics.Process.GetProcesses())
            using (process)
            {
                string? name = null;
                try
                {
                    if (process.MainWindowHandle != 0 && process.MainWindowTitle.Length > 0)
                        name = process.ProcessName + ".exe";
                }
                catch (InvalidOperationException)
                {
                    // It was closed just now.
                }

                if (name is not null)
                    yield return name;
            }
    }

    public bool CanPaste => true;
    public void AskForPermission() { }

    public PasteTarget FindTarget()
    {
        nint window = Win32.GetForegroundWindow();
        if (window == 0)
            return new PasteTarget(0, null, null);
        (int, int, int, int)? caret = null;
        // Another program answers here, and it may hang. Then the window opens at the mouse.
        var search = new Thread(() => caret = FindCaret(window)) { IsBackground = true };
        search.SetApartmentState(ApartmentState.MTA);
        search.Start();
        search.Join(150);
        return new PasteTarget(window, Win32.ProgramOf(window), caret);
    }

    private static (int, int, int, int)? FindCaret(nint window)
    {
        try
        {
            var info = new Win32.GuiThreadInfo { Size = sizeof(Win32.GuiThreadInfo) };
            uint thread = Win32.GetWindowThreadProcessId(window, out _);
            if (Win32.GetGUIThreadInfo(thread, ref info) && info.Caret != 0 && info.CaretArea.Bottom > info.CaretArea.Top)
            {
                var corner = new Win32.Point { X = info.CaretArea.Left, Y = info.CaretArea.Top };
                Win32.ClientToScreen(info.Caret, ref corner);
                return (corner.X, corner.Y, Math.Max(1, info.CaretArea.Right - info.CaretArea.Left), info.CaretArea.Bottom - info.CaretArea.Top);
            }

            return Accessibility.CaretOf(info.Focus != 0 ? info.Focus : window) ?? Accessibility.FocusedCaret();
        }
        catch (Exception ex) when (ex is COMException or DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    public PasteResult Paste(PasteTarget target)
    {
        if (!BringToFront(target))
            return PasteResult.OnlyCopied;
        var keys = LetGoOfHeldKeys();
        string app = target.App ?? "";
        // While copies are pasted in turn, someone holds Ctrl and presses V again and again. Ctrl must still be down after this.
        bool holdsControl = Win32.GetAsyncKeyState(Control) < 0;
        if (holdsControl && !ShiftInsert.Contains(app))
            keys.AddRange(ControlShiftV.Contains(app) ? [(V, true), (Shift, false), (V, false), (V, true), (Shift, true)] : [(V, true), (V, false), (V, true)]);
        else if (ShiftInsert.Contains(app))
        {
            if (holdsControl)
                keys.Add((Control, true));
            keys.AddRange([(Shift, false), (Insert, false), (Insert, true), (Shift, true)]);
            if (holdsControl)
                keys.Add((Control, false));
        }
        else if (ControlShiftV.Contains(app))
            keys.AddRange([(Control, false), (Shift, false), (V, false), (V, true), (Shift, true), (Control, true)]);
        else
            keys.AddRange([(Control, false), (V, false), (V, true), (Control, true)]);
        return Press(keys) ? PasteResult.Pasted : PasteResult.OnlyCopied;
    }

    public bool? IsAnyModifierDown => new[] { (int)Shift, Control, Alt, LeftWindows, RightWindows }.Any(key => Win32.GetAsyncKeyState(key) < 0);

    public bool CanType => true;

    public PasteResult Type(string text, PasteTarget target)
    {
        if (!BringToFront(target))
            return PasteResult.OnlyCopied;
        if (LetGoOfHeldKeys() is { Count: > 0 } held)
            Press(held);
        const ushort enter = 0x0D, tab = 0x09;
        var inputs = stackalloc Win32.Input[2];
        foreach (char letter in text.ReplaceLineEndings("\n"))
        {
            // Someone clicked elsewhere, and the rest must not land there.
            if (Win32.GetForegroundWindow() != target.Window)
                return PasteResult.OnlyCopied;
            if (letter is '\n' or '\t')
            {
                ushort key = letter == '\n' ? enter : tab;
                Press([(key, false), (key, true)]);
            }
            else
            {
                const uint up = 2, unicode = 4;
                for (int i = 0; i < 2; i++)
                    inputs[i] = new Win32.Input { Type = 1, Key = new Win32.KeyInput { Scan = letter, Flags = unicode | (i == 1 ? up : 0) } };
                if (Win32.SendInput(2, inputs, sizeof(Win32.Input)) != 2)
                    return PasteResult.OnlyCopied;
            }

            Thread.Sleep(4); // remote desktops and old programs lose letters that come faster
        }

        return PasteResult.Pasted;
    }

    /// <summary>False when it can't get the keys. Nothing may be pressed then, because another program would get it.</summary>
    private static bool BringToFront(PasteTarget target)
    {
        if (target.Window == 0 || !Win32.IsWindow(target.Window))
            return false;
        // Windows drops keys for programs that run as administrator without saying so.
        if (IsAdministrator(target.Window) && !Environment.IsPrivilegedProcess)
        {
            Win32.SetForegroundWindow(target.Window);
            return false;
        }

        for (int attempt = 0; attempt < 50 && Win32.GetForegroundWindow() != target.Window; attempt++)
        {
            if (attempt % 10 == 0)
                Win32.SetForegroundWindow(target.Window);
            Thread.Sleep(10);
        }

        if (Win32.GetForegroundWindow() != target.Window)
            return false;
        WaitUntilReady(target.Window);
        return Win32.GetForegroundWindow() == target.Window; // waiting took a moment, too
    }

    /// <summary>Whoever still holds the keys of the shortcut would otherwise press Ctrl+Alt+V.</summary>
    private static List<(ushort Key, bool Up)> LetGoOfHeldKeys()
    {
        var keys = new List<(ushort Key, bool Up)>();
        foreach (ushort held in (ReadOnlySpan<ushort>)[Shift, Alt, LeftWindows, RightWindows])
            if (Win32.GetAsyncKeyState(held) < 0)
            {
                // Alone, letting go of Alt or the Windows key opens a menu.
                if (held is Alt or LeftWindows or RightWindows)
                    keys.AddRange([(0xE8, false), (0xE8, true)]);
                keys.Add((held, true));
            }

        return keys;
    }

    /// <summary>
    /// The text field gets the focus a moment after its window. A busy program takes longer than others, and would lose the
    /// keys. One that never says where its focus is gets them after a tenth of a second.
    /// </summary>
    private static void WaitUntilReady(nint window)
    {
        const uint NotWhenHung = 2;
        for (long start = Environment.TickCount64; Environment.TickCount64 - start < 500;)
        {
            var info = new Win32.GuiThreadInfo { Size = sizeof(Win32.GuiThreadInfo) };
            bool answers = Win32.SendMessageTimeoutW(window, 0, 0, 0, NotWhenHung, 200, out _) != 0;
            bool hasFocus = Win32.GetGUIThreadInfo(0, ref info) && info.Focus != 0 || Environment.TickCount64 - start > 100;
            // Someone is reading what was just put there, such as the clipboard history of Windows.
            if (answers && hasFocus && Win32.GetOpenClipboardWindow() == 0)
                break;
            Thread.Sleep(5);
        }

        Thread.Sleep(20);
    }

    private static bool Press(List<(ushort Key, bool Up)> keys)
    {
        var inputs = new Win32.Input[keys.Count];
        for (int i = 0; i < keys.Count; i++)
        {
            bool extended = keys[i].Key is Insert or LeftWindows or RightWindows;
            inputs[i] = new Win32.Input { Type = 1, Key = new Win32.KeyInput { Key = keys[i].Key, Flags = (keys[i].Up ? 2u : 0) | (extended ? 1u : 0) } };
        }

        fixed (Win32.Input* first = inputs)
            return Win32.SendInput((uint)inputs.Length, first, sizeof(Win32.Input)) == inputs.Length;
    }

    private static bool IsAdministrator(nint window)
    {
        Win32.GetWindowThreadProcessId(window, out uint process);
        nint handle = Win32.OpenProcess(0x1000, false, process);
        if (handle == 0)
            return Marshal.GetLastPInvokeError() == 5;
        try
        {
            if (!Win32.OpenProcessToken(handle, 8, out nint token))
                return Marshal.GetLastPInvokeError() == 5;
            bool elevated = Win32.GetTokenInformation(token, 20, out int value, 4, out _) && value != 0;
            Win32.CloseHandle(token);
            return elevated;
        }
        finally
        {
            Win32.CloseHandle(handle);
        }
    }
}

/// <summary>What Windows' two ways for screen readers know about the text cursor. Called without any library, by place in their tables.</summary>
internal static unsafe partial class Accessibility
{
    [LibraryImport("oleacc")] private static partial int AccessibleObjectFromWindow(nint window, uint part, in Guid type, out nint item);
    [LibraryImport("ole32")] private static partial int CoInitializeEx(nint reserved, uint mode);
    [LibraryImport("ole32")] private static partial int CoCreateInstance(in Guid type, nint outer, uint where, in Guid wanted, out nint item);
    [LibraryImport("oleaut32")] private static partial int SafeArrayAccessData(nint array, out double* data);
    [LibraryImport("oleaut32")] private static partial int SafeArrayUnaccessData(nint array);
    [LibraryImport("oleaut32")] private static partial int SafeArrayGetUBound(nint array, uint dimension, out int bound);
    [LibraryImport("oleaut32")] private static partial int SafeArrayDestroy(nint array);

    [StructLayout(LayoutKind.Sequential)] private struct Variant { public ushort Type, A, B, C; public nint Value, More; }

    private static void* Method(nint item, int place) => (*(void***)item)[place];
    private static void Release(nint item)
    {
        if (item != 0)
            ((delegate* unmanaged<nint, uint>)Method(item, 2))(item);
    }

    /// <summary>The caret as an accessible object. Browsers and everything made with them have it, also without a screen reader.</summary>
    public static (int, int, int, int)? CaretOf(nint window)
    {
        const uint caret = 0xFFFFFFF8;
        var accessible = new Guid("618736e0-3c3d-11cf-810c-00aa00389b71");
        if (AccessibleObjectFromWindow(window, caret, accessible, out nint item) != 0 || item == 0)
            return null;
        try
        {
            int x, y, width, height;
            int result = ((delegate* unmanaged<nint, int*, int*, int*, int*, Variant, int>)Method(item, 22))(item, &x, &y, &width, &height, new Variant { Type = 3 });
            return result == 0 && height > 0 && (x != 0 || y != 0) ? (x, y, Math.Max(1, width), height) : null;
        }
        finally
        {
            Release(item);
        }
    }

    /// <summary>The text field with the focus, through UI Automation: where its cursor is, or else the field.</summary>
    public static (int, int, int, int)? FocusedCaret()
    {
        CoInitializeEx(0, 0);
        nint automation = 0, element = 0, pattern = 0, range = 0, ranges = 0;
        try
        {
            var type = new Guid("ff48dba4-60ef-4201-aa87-54103eef594e");
            var wanted = new Guid("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee");
            if (CoCreateInstance(type, 0, 1, wanted, out automation) != 0 || automation == 0)
                return null;
            if (((delegate* unmanaged<nint, nint*, int>)Method(automation, 8))(automation, &element) != 0 || element == 0)
                return null;
            const int text = 10014, text2 = 10024;
            var get = (delegate* unmanaged<nint, int, nint*, int>)Method(element, 16);
            if (get(element, text2, &pattern) == 0 && pattern != 0)
            {
                // The table of the object that comes back is the general one. It has to be asked for the right one.
                var textPattern2 = new Guid("506a921a-fcc9-409f-b23b-37eb74106872");
                nint exact = 0;
                ((delegate* unmanaged<nint, Guid*, nint*, int>)Method(pattern, 0))(pattern, &textPattern2, &exact);
                if (exact != 0)
                {
                    int active;
                    ((delegate* unmanaged<nint, int*, nint*, int>)Method(exact, 10))(exact, &active, &range);
                    Release(exact);
                }
            }

            if (range == 0)
            {
                Release(pattern);
                pattern = 0;
                if (get(element, text, &pattern) == 0 && pattern != 0)
                {
                    var textPattern = new Guid("32eba289-3583-42c9-9c59-3b6d9a1e9b6a");
                    nint exact = 0;
                    ((delegate* unmanaged<nint, Guid*, nint*, int>)Method(pattern, 0))(pattern, &textPattern, &exact);
                    if (exact != 0)
                    {
                        ((delegate* unmanaged<nint, nint*, int>)Method(exact, 5))(exact, &ranges);
                        Release(exact);
                    }

                    int count = 0;
                    if (ranges != 0 && ((delegate* unmanaged<nint, int*, int>)Method(ranges, 3))(ranges, &count) == 0 && count > 0)
                        ((delegate* unmanaged<nint, int, nint*, int>)Method(ranges, 4))(ranges, 0, &range);
                }
            }

            if (range != 0)
            {
                if (BoundsOf(range) is { } bounds)
                    return bounds;
                // Nothing is selected, so there is no area. The letter beside the cursor has one.
                const int letter = 0;
                if (((delegate* unmanaged<nint, int, int>)Method(range, 6))(range, letter) == 0 && BoundsOf(range) is { } beside)
                    return beside with { Item3 = 1 };
            }

            return null;
        }
        finally
        {
            foreach (nint item in (ReadOnlySpan<nint>)[range, ranges, pattern, element, automation])
                Release(item);
        }
    }

    private static (int, int, int, int)? BoundsOf(nint range)
    {
        nint array = 0;
        if (((delegate* unmanaged<nint, nint*, int>)Method(range, 10))(range, &array) != 0 || array == 0)
            return null;
        try
        {
            if (SafeArrayGetUBound(array, 1, out int last) != 0 || last < 3 || SafeArrayAccessData(array, out double* data) != 0)
                return null;
            var bounds = ((int)data[0], (int)data[1], Math.Max(1, (int)data[2]), (int)data[3]);
            SafeArrayUnaccessData(array);
            return bounds.Item4 > 0 ? bounds : null;
        }
        finally
        {
            SafeArrayDestroy(array);
        }
    }
}
