using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace OddClipboard.Platform.Linux;

/// <summary>
/// The clipboard of X. On X the program that copied has to answer everyone who pastes, so this also answers for what we
/// put there. GNOME on Wayland keeps the clipboard of X the same as its own, so this is also how it works there.
/// </summary>
internal sealed unsafe partial class X11Clipboard : IClipboard
{
    private const int SelectionClear = 29, SelectionRequest = 30, SelectionNotify = 31, PropertyNotify = 28;
    private const nint AnyType = 0, AtomType = 4, StringType = 31;

    private readonly ConcurrentQueue<Action> _work = new();
    private readonly Dictionary<string, nint> _atoms = [];
    private readonly Dictionary<(nint Window, nint Property), (byte[] Data, int At, nint Type)> _sending = [];
    private Thread? _thread;
    private nint _display, _window, _root, _clipboard, _incremental, _targets, _inbox;
    private int _fixes, _wakeRead, _wakeWrite;
    private volatile bool _stops;
    private bool _changed, _ownsIt;
    private nint _ownedSince;
    private List<(string Name, byte[] Data)> _offered = [];
    private bool _ownIsSecret;
    private ClipContent? _last;
    private long _largestPart = 256 * 1024;
    private static readonly ErrorHandler IgnoreErrors = (_, _) => 0;

    public event Action<ClipSnapshot>? Copied;
    public Func<string?, bool> Wants { get; set; } = _ => true;
    public long Largest { get; set; } = 64 << 20;
    public string? Problem { get; private set; }

    internal void SetProblem(string text) => Problem ??= text;

    /// <summary>Null without an X server.</summary>
    public static X11Clipboard? Open()
    {
        try
        {
            XInitThreads();
            nint display = XOpenDisplay(null);
            if (display == 0)
                return null;
            var clipboard = new X11Clipboard { _display = display };
            clipboard.Prepare();
            return clipboard;
        }
        catch (DllNotFoundException)
        {
            return null;
        }
    }

    private void Prepare()
    {
        // A window can close while we answer it. Without this, X would end the whole program for it.
        XSetErrorHandler(IgnoreErrors);
        _root = XDefaultRootWindow(_display);
        _window = XCreateSimpleWindow(_display, _root, -10, -10, 1, 1, 0, 0, 0);
        XSelectInput(_display, _window, 1 << 22);
        _clipboard = Atom("CLIPBOARD");
        _incremental = Atom("INCR");
        _targets = Atom("TARGETS");
        _inbox = Atom("ODDCLIPBOARD_INBOX");
        _largestPart = Math.Max(4096, Math.Min(XMaxRequestSize(_display) * 4L - 1024, 1 << 20));
        if (XFixesQueryExtension(_display, out _fixes, out _) == 0)
            Problem = "This desktop doesn't tell apps about copies.";
        (_wakeRead, _wakeWrite) = Libc.Pipe(Libc.CloseOnExec | Libc.NonBlocking);
        _thread = new Thread(Loop) { IsBackground = true, Name = "Clipboard" };
        _thread.Start();
    }

    public void Start() => Run(() =>
    {
        XFixesSelectSelectionInput(_display, _window, _clipboard, 7);
        XFlush(_display);
        return true;
    });

    private nint Atom(string name)
    {
        if (!_atoms.TryGetValue(name, out nint atom))
            _atoms[name] = atom = XInternAtom(_display, name, 0);
        return atom;
    }

    private string? NameOf(nint atom)
    {
        nint text = XGetAtomName(_display, atom);
        if (text == 0)
            return null;
        var name = Marshal.PtrToStringUTF8(text);
        XFree(text);
        return name;
    }

    private void Loop()
    {
        var items = stackalloc Libc.PollItem[2];
        var drain = stackalloc byte[64];
        while (!_stops)
        {
            while (!_stops && XPending(_display) > 0)
            {
                XEvent e;
                XNextEvent(_display, &e);
                Handle(ref e);
            }

            while (_work.TryDequeue(out var work))
                work();
            if (_changed)
            {
                _changed = false;
                try
                {
                    ReadNow();
                }
                catch (Exception ex)
                {
                    Copied?.Invoke(new ClipSnapshot(new ClipContent([])) { Failure = ex });
                }

                continue;
            }

            if (XPending(_display) > 0 || !_work.IsEmpty)
                continue;
            items[0] = new Libc.PollItem { File = XConnectionNumber(_display), Wanted = 1 };
            items[1] = new Libc.PollItem { File = _wakeRead, Wanted = 1 };
            Libc.poll(items, 2, -1);
            if (items[1].Got != 0)
                while (Libc.read(_wakeRead, drain, 64) > 0) { }
        }

        XDestroyWindow(_display, _window);
        XCloseDisplay(_display);
        Libc.close(_wakeRead);
        Libc.close(_wakeWrite);
    }

    private void Handle(ref XEvent e)
    {
        if (e.Type == _fixes)
        {
            if (e.Fixes.Selection != _clipboard)
                return;
            if (e.Fixes.Owner == 0)
            {
                // The program that copied was closed, and took the copy with it. We still have it.
                if (_last is { } last && !_ownsIt)
                    Offer(last, secret: false);
            }
            else if (e.Fixes.Owner != _window)
                _changed = true;
            return;
        }

        switch (e.Type)
        {
            case SelectionRequest:
                Answer(ref e.Request);
                break;
            case SelectionClear when e.Clear.Selection == _clipboard:
                _ownsIt = false;
                _offered = [];
                break;
            case PropertyNotify when e.Property.State == 1:
                SendMore(e.Property.Window, e.Property.Atom);
                break;
        }
    }

    // Reading what others copied

    private void ReadNow()
    {
        string? app = ActiveApp();
        _last = null;
        var names = Names();
        if (names.Count == 0)
            return;
        var nothing = new ClipContent([]);
        if (names.Contains(LinuxFormats.Own))
        {
            Copied?.Invoke(new ClipSnapshot(nothing) { IsOwn = true });
            return;
        }

        if (LinuxFormats.IsSecret(names, name => Ask(name, 4096, out _)))
        {
            Copied?.Invoke(new ClipSnapshot(nothing) { IsSecret = true, SourceApp = app });
            return;
        }

        if (!Wants(app))
        {
            Copied?.Invoke(new ClipSnapshot(nothing) { SourceApp = app });
            return;
        }

        bool tooLarge = false;
        var content = LinuxFormats.Read(names, name =>
        {
            var data = Ask(name, Largest, out bool over);
            tooLarge |= over;
            return data;
        }, Largest);
        // Another copy came while this one was read, so it may be half of each.
        if (_changed)
            return;
        _last = content.IsEmpty ? null : content;
        Copied?.Invoke(new ClipSnapshot(content) { SourceApp = app, WasTooLarge = tooLarge });
    }

    /// <summary>One form of what is on the clipboard. Answers others while it waits, or two programs could wait for each other.</summary>
    private byte[]? Ask(string name, long largest, out bool tooLarge)
    {
        tooLarge = false;
        XDeleteProperty(_display, _window, _inbox);
        XConvertSelection(_display, _clipboard, Atom(name), _inbox, _window, 0);
        XEvent e;
        if (!WaitFor(&e, SelectionNotify, e => e->Notify.Selection == _clipboard, 3000) || e.Notify.Property == 0)
            return null;
        var data = TakeProperty(out nint type, largest, out tooLarge);
        if (data is null || type != _incremental)
            return data;
        // Large things come in parts. Each is sent after the one before was taken away.
        using var all = new MemoryStream();
        while (WaitFor(&e, PropertyNotify, e => e->Property.Window == _window && e->Property.Atom == _inbox && e->Property.State == 0, 5000))
        {
            var part = TakeProperty(out _, largest, out tooLarge);
            if (part is null)
                return null;
            if (part.Length == 0)
                return all.ToArray();
            all.Write(part);
            if (all.Length > largest)
            {
                tooLarge = true;
                return null;
            }
        }

        return null;
    }

    private delegate bool Matches(XEvent* e);

    private bool WaitFor(XEvent* e, int type, Matches fits, int milliseconds)
    {
        long end = Environment.TickCount64 + milliseconds;
        while (!_stops)
        {
            while (XPending(_display) > 0)
            {
                XNextEvent(_display, e);
                if (e->Type == type && fits(e))
                    return true;
                Handle(ref *e);
            }

            int left = (int)(end - Environment.TickCount64);
            if (left <= 0)
                return false;
            var item = new Libc.PollItem { File = XConnectionNumber(_display), Wanted = 1 };
            Libc.poll(&item, 1, left);
        }

        return false;
    }

    private byte[]? TakeProperty(out nint type, long largest, out bool tooLarge)
    {
        tooLarge = false;
        using var all = new MemoryStream();
        nint offset = 0;
        while (true)
        {
            if (XGetWindowProperty(_display, _window, _inbox, offset, 65536, 0, AnyType, out type, out int bits, out nint count, out nint left, out nint data) != 0 || type == 0)
                return null;
            // X gives numbers of 32 bits in the size of a long.
            int length = (int)count * (bits == 32 ? sizeof(nint) : bits / 8);
            all.Write(new ReadOnlySpan<byte>((void*)data, length));
            XFree(data);
            offset += (nint)((long)count * bits / 32);
            tooLarge = all.Length > largest;
            if (left == 0 || tooLarge)
                break;
        }

        XDeleteProperty(_display, _window, _inbox);
        XFlush(_display);
        return tooLarge ? null : all.ToArray();
    }

    // Giving out what we put there

    public bool Write(ClipContent content, bool secret = false) => Run(() =>
    {
        _last = null;
        return Offer(content, secret);
    });

    private bool Offer(ClipContent content, bool secret)
    {
        _offered = LinuxFormats.Write(content, secret);
        _ownIsSecret = secret;
        _ownedSince = ServerTime();
        XSetSelectionOwner(_display, _clipboard, _window, _ownedSince);
        XFlush(_display);
        return _ownsIt = XGetSelectionOwner(_display, _clipboard) == _window;
    }

    /// <summary>The time as X counts it, which it only says with an event.</summary>
    private nint ServerTime()
    {
        nint mark = Atom("ODDCLIPBOARD_TIME");
        byte nothing = 0;
        XChangeProperty(_display, _window, mark, StringType, 8, 0, &nothing, 0);
        XEvent e;
        return WaitFor(&e, PropertyNotify, e => e->Property.Window == _window && e->Property.Atom == mark, 1000) ? e.Property.Time : 0;
    }

    private void Answer(ref RequestEvent request)
    {
        // Very old programs don't say where they want it.
        nint property = request.Property != 0 ? request.Property : request.Target;
        var name = NameOf(request.Target);
        bool done = true;
        if (!_ownsIt || request.Selection != _clipboard)
            done = false;
        else if (request.Target == _targets)
        {
            var names = _offered.Select(format => Atom(format.Name)).Prepend(_targets).Append(Atom("TIMESTAMP")).Append(Atom("SAVE_TARGETS")).ToArray();
            fixed (nint* start = names)
                XChangeProperty(_display, request.Requestor, property, AtomType, 32, 0, (byte*)start, names.Length);
        }
        else if (name == "TIMESTAMP")
        {
            nint time = _ownedSince;
            XChangeProperty(_display, request.Requestor, property, Atom("INTEGER"), 32, 0, (byte*)&time, 1);
        }
        else if (_offered.FirstOrDefault(format => format.Name == name) is { Data: { } data })
        {
            if (data.Length <= _largestPart)
                fixed (byte* start = data)
                    XChangeProperty(_display, request.Requestor, property, request.Target, 8, 0, start, data.Length);
            else
            {
                // It takes the property away when it wants the next part, and we have to hear about that.
                XSelectInput(_display, request.Requestor, 1 << 22);
                nint size = data.Length;
                XChangeProperty(_display, request.Requestor, property, _incremental, 32, 0, (byte*)&size, 1);
                _sending[(request.Requestor, property)] = (data, 0, request.Target);
            }
        }
        else
            done = false;

        var e = new XEvent();
        e.Notify = new NotifyEvent { Type = SelectionNotify, Display = _display, Requestor = request.Requestor, Selection = request.Selection, Target = request.Target, Property = done ? property : 0, Time = request.Time };
        XSendEvent(_display, request.Requestor, 0, 0, &e);
        XFlush(_display);
    }

    private void SendMore(nint window, nint property)
    {
        if (!_sending.TryGetValue((window, property), out var sending))
            return;
        int length = (int)Math.Min(sending.Data.Length - sending.At, _largestPart);
        fixed (byte* start = sending.Data)
            XChangeProperty(_display, window, property, sending.Type, 8, 0, start + sending.At, length);
        XFlush(_display);
        // An empty part says that it was the last one.
        if (length == 0)
            _sending.Remove((window, property));
        else
            _sending[(window, property)] = sending with { At = sending.At + length };
    }

    public ClipText ReadText() => Run(() =>
    {
        if (_ownsIt)
            return new ClipText(_offered.FirstOrDefault(format => format.Name == "UTF8_STRING").Data is { } own ? Encoding.UTF8.GetString(own) : null, _ownIsSecret);
        return new ClipText(Ask("UTF8_STRING", 16 << 20, out _) is { } text ? Encoding.UTF8.GetString(text) : null, LinuxFormats.IsSecret(Names(), name => Ask(name, 4096, out _)));
    });

    /// <summary>The forms that what is on the clipboard comes in.</summary>
    private List<string> Names()
    {
        var names = new List<string>();
        if (Ask("TARGETS", 1 << 20, out _) is { } list)
            foreach (nint atom in MemoryMarshal.Cast<byte, nint>(list.AsSpan(0, list.Length / 8 * 8)))
                if (atom != 0 && NameOf(atom) is { } name)
                    names.Add(name);
        return names;
    }

    public bool KnowsPrograms => !IsWayland;
    private static bool IsWayland => Environment.GetEnvironmentVariable("XDG_SESSION_TYPE") == "wayland";

    // The programs around

    /// <summary>What the window in front calls its kind, like firefox. On Wayland there is no such thing.</summary>
    private string? ActiveApp() => IsWayland ? null : AppOf(ActiveWindow());

    private nint ActiveWindow() => ActiveWindow(_display);

    private static nint ActiveWindow(nint display)
    {
        nint window = 0;
        if (XGetWindowProperty(display, XDefaultRootWindow(display), XInternAtom(display, "_NET_ACTIVE_WINDOW", 0), 0, 1, 0, AnyType, out _, out _, out nint count, out _, out nint data) == 0 && data != 0)
        {
            if (count > 0)
                window = *(nint*)data;
            XFree(data);
        }

        return window;
    }

    /// <summary>The kinds of all windows, on a connection of its own. On Wayland those that still use X.</summary>
    internal static IReadOnlyList<string> OpenApps()
    {
        nint display = XOpenDisplay(null);
        if (display == 0)
            return [];
        try
        {
            var apps = new List<string>();
            if (XGetWindowProperty(display, XDefaultRootWindow(display), XInternAtom(display, "_NET_CLIENT_LIST", 0), 0, 1024, 0, AnyType, out _, out _, out nint count, out _, out nint data) == 0 && data != 0)
            {
                for (nint i = 0; i < count; i++)
                    if (AppOf(display, ((nint*)data)[i]) is { } app)
                        apps.Add(app);
                XFree(data);
            }

            return apps;
        }
        finally
        {
            XCloseDisplay(display);
        }
    }

    private string? AppOf(nint window) => AppOf(_display, window);

    private static string? AppOf(nint display, nint window)
    {
        if (window == 0 || XGetWindowProperty(display, window, XInternAtom(display, "WM_CLASS", 0), 0, 256, 0, AnyType, out _, out int bits, out nint count, out _, out nint data) != 0 || data == 0)
            return null;
        // Two names after each other. The second is the kind.
        var names = bits == 8 ? Encoding.UTF8.GetString((byte*)data, (int)count).Split('\0', StringSplitOptions.RemoveEmptyEntries) : [];
        XFree(data);
        return names.LastOrDefault();
    }

    internal PasteTarget FindTarget() => Run(() =>
    {
        nint window = ActiveWindow();
        return new PasteTarget(window, AppOf(window), null);
    }) ?? new PasteTarget(0, null, null);

    internal bool Press(PasteTarget target, bool shift)
    {
        return Run(() =>
        {
            if (XTestQueryExtension(_display, out _, out _, out _, out _) == 0)
                return false;
            if (!BringToFront(target))
                return false;
            Thread.Sleep(30);
            const nint control = 0xFFE3, shiftKey = 0xFFE1, v = 0x76;
            ReleaseModifiers(_display);

            void Key(nint symbol, int down) => XTestFakeKeyEvent(_display, XKeysymToKeycode(_display, symbol), down, 0);
            Key(control, 1);
            if (shift)
                Key(shiftKey, 1);
            Key(v, 1);
            Key(v, 0);
            if (shift)
                Key(shiftKey, 0);
            Key(control, 0);
            XFlush(_display);
            return true;
        });
    }

    /// <summary>False when something else came to the front. It must not get what was meant for another program.</summary>
    private bool BringToFront(PasteTarget target)
    {
        if (target.Window == 0 || ActiveWindow() == target.Window)
            return true;
        var e = new XEvent();
        e.Message = new MessageEvent { Type = 33, Display = _display, Window = target.Window, MessageType = Atom("_NET_ACTIVE_WINDOW"), Format = 32, First = 2 };
        XSendEvent(_display, _root, 0, 1 << 19 | 1 << 20, &e);
        XFlush(_display);
        for (int i = 0; i < 50 && ActiveWindow() != target.Window; i++)
            Thread.Sleep(10);
        return ActiveWindow() == target.Window;
    }

    /// <summary>Whatever is still held from the shortcut would change what the next keys mean.</summary>
    private static void ReleaseModifiers(nint display)
    {
        var held = stackalloc byte[32];
        XQueryKeymap(display, held);
        foreach (nint symbol in (ReadOnlySpan<nint>)[0xFFE1, 0xFFE2, 0xFFE3, 0xFFE4, 0xFFE9, 0xFFEA, 0xFFEB, 0xFFEC])
        {
            byte code = XKeysymToKeycode(display, symbol);
            if (code != 0 && (held[code / 8] & 1 << code % 8) != 0)
                XTestFakeKeyEvent(display, code, 0, 0);
        }
    }

    /// <summary>Whether Ctrl, Alt, Shift, or the Super key is down.</summary>
    internal bool IsAnyModifierDown => Run(() =>
    {
        var held = stackalloc byte[32];
        XQueryKeymap(_display, held);
        foreach (nint symbol in (ReadOnlySpan<nint>)[0xFFE1, 0xFFE2, 0xFFE3, 0xFFE4, 0xFFE9, 0xFFEA, 0xFFEB, 0xFFEC])
            if (XKeysymToKeycode(_display, symbol) is not 0 and var code && (held[code / 8] & 1 << code % 8) != 0)
                return true;
        return false;
    });

    private T? Run<T>(Func<T> work)
    {
        if (_stops)
            return default;
        if (Thread.CurrentThread == _thread)
            return work();
        var done = new TaskCompletionSource<T?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _work.Enqueue(() =>
        {
            try { done.TrySetResult(work()); }
            catch (Exception ex) { Trace.TraceError(ex.ToString()); done.TrySetResult(default); }
        });
        Wake();
        return done.Task.Wait(TimeSpan.FromSeconds(8)) ? done.Task.Result : default;
    }

    private void Wake()
    {
        byte one = 1;
        Libc.write(_wakeWrite, &one, 1);
    }

    public void Dispose()
    {
        if (_stops)
            return;
        _stops = true;
        Wake();
        if (Thread.CurrentThread != _thread)
            _thread?.Join(1000);
    }

    // libX11 and friends

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int ErrorHandler(nint display, nint error);

    [StructLayout(LayoutKind.Explicit, Size = 192)]
    private struct XEvent
    {
        [FieldOffset(0)] public int Type;
        [FieldOffset(0)] public RequestEvent Request;
        [FieldOffset(0)] public NotifyEvent Notify;
        [FieldOffset(0)] public ClearEvent Clear;
        [FieldOffset(0)] public PropertyEvent Property;
        [FieldOffset(0)] public FixesEvent Fixes;
        [FieldOffset(0)] public MessageEvent Message;
    }

    [StructLayout(LayoutKind.Sequential)] private struct RequestEvent { public int Type; public nint Serial; public int Sent; public nint Display, Owner, Requestor, Selection, Target, Property, Time; }
    [StructLayout(LayoutKind.Sequential)] private struct NotifyEvent { public int Type; public nint Serial; public int Sent; public nint Display, Requestor, Selection, Target, Property, Time; }
    [StructLayout(LayoutKind.Sequential)] private struct ClearEvent { public int Type; public nint Serial; public int Sent; public nint Display, Window, Selection, Time; }
    [StructLayout(LayoutKind.Sequential)] private struct PropertyEvent { public int Type; public nint Serial; public int Sent; public nint Display, Window, Atom, Time; public int State; }
    [StructLayout(LayoutKind.Sequential)] private struct FixesEvent { public int Type; public nint Serial; public int Sent; public nint Display, Window; public int Subtype; public nint Owner, Selection, Time, SelectionTime; }
    [StructLayout(LayoutKind.Sequential)] private struct MessageEvent { public int Type; public nint Serial; public int Sent; public nint Display, Window, MessageType; public int Format; public nint First, Second, Third, Fourth, Fifth; }

    private const string X = "libX11.so.6", Xfixes = "libXfixes.so.3", Xtest = "libXtst.so.6";
    [LibraryImport(X)] private static partial int XInitThreads();
    [LibraryImport(X, StringMarshalling = StringMarshalling.Utf8)] private static partial nint XOpenDisplay(string? name);
    [LibraryImport(X)] private static partial int XCloseDisplay(nint display);
    [DllImport(X)] private static extern nint XSetErrorHandler(ErrorHandler handler);
    [LibraryImport(X)] private static partial nint XDefaultRootWindow(nint display);
    [LibraryImport(X)] private static partial nint XCreateSimpleWindow(nint display, nint parent, int x, int y, uint width, uint height, uint border, nint borderColor, nint background);
    [LibraryImport(X)] private static partial int XDestroyWindow(nint display, nint window);
    [LibraryImport(X)] private static partial int XSelectInput(nint display, nint window, nint mask);
    [LibraryImport(X, StringMarshalling = StringMarshalling.Utf8)] private static partial nint XInternAtom(nint display, string name, int onlyIfExists);
    [LibraryImport(X)] private static partial nint XGetAtomName(nint display, nint atom);
    [LibraryImport(X)] private static partial int XFree(nint data);
    [LibraryImport(X)] private static partial int XPending(nint display);
    [LibraryImport(X)] private static partial int XNextEvent(nint display, XEvent* e);
    [LibraryImport(X)] private static partial int XSendEvent(nint display, nint window, int propagate, nint mask, XEvent* e);
    [LibraryImport(X)] private static partial int XFlush(nint display);
    [LibraryImport(X)] private static partial int XConnectionNumber(nint display);
    [LibraryImport(X)] private static partial nint XMaxRequestSize(nint display);
    [LibraryImport(X)] private static partial int XConvertSelection(nint display, nint selection, nint target, nint property, nint requestor, nint time);
    [LibraryImport(X)] private static partial int XSetSelectionOwner(nint display, nint selection, nint owner, nint time);
    [LibraryImport(X)] private static partial nint XGetSelectionOwner(nint display, nint selection);
    [LibraryImport(X)] private static partial int XDeleteProperty(nint display, nint window, nint property);
    [LibraryImport(X)] private static partial int XChangeProperty(nint display, nint window, nint property, nint type, int bits, int mode, byte* data, int count);
    [LibraryImport(X)] private static partial int XGetWindowProperty(nint display, nint window, nint property, nint offset, nint length, int delete, nint wanted, out nint type, out int bits, out nint count, out nint left, out nint data);
    [LibraryImport(X)] private static partial byte XKeysymToKeycode(nint display, nint symbol);
    [LibraryImport(X)] private static partial int XQueryKeymap(nint display, byte* keys);
    [LibraryImport(Xfixes)] private static partial int XFixesQueryExtension(nint display, out int events, out int errors);
    [LibraryImport(Xfixes)] private static partial void XFixesSelectSelectionInput(nint display, nint window, nint selection, nint mask);
    [LibraryImport(Xtest)] private static partial int XTestQueryExtension(nint display, out int events, out int errors, out int major, out int minor);
    [LibraryImport(Xtest)] private static partial int XTestFakeKeyEvent(nint display, uint key, int down, nint delay);
}
