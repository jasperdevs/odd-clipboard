using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace OddClipboard.Platform.Windows;

/// <summary>
/// The clipboard of Windows. It lives on a thread of its own with a window nobody sees: another program may take long to
/// hand over what was copied, and only this thread waits for it.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
internal sealed unsafe class WindowsClipboard : IClipboard
{
    private const nint ReadTimer = 1;
    private static readonly HashSet<string> RemotePrograms = new(StringComparer.OrdinalIgnoreCase) { "rdpclip.exe", "mstsc.exe", "msrdc.exe", "vmtoolsd.exe", "VBoxTray.exe", "vmware-vmx.exe", "VirtualBoxVM.exe" };
    [ThreadStatic] private static WindowsClipboard? _current;

    private readonly ConcurrentQueue<Action> _work = new();
    private readonly ManualResetEventSlim _ready = new();
    private Thread? _thread;
    private nint _window;
    private uint _lastSeen, _ownFormat;
    private string? _foreground;
    private bool _listens, _waiting;
    private int _attempts;

    public event Action<ClipSnapshot>? Copied;
    public Func<string?, bool> Wants { get; set; } = _ => true;
    public long Largest { get; set; } = 64 << 20;
    public string? Problem { get; private set; }

    public void Start()
    {
        EnsureThread();
        Run(() =>
        {
            _lastSeen = Win32.GetClipboardSequenceNumber();
            _listens = Win32.AddClipboardFormatListener(_window);
            if (!_listens)
                Problem = "Windows does not tell OddClipboard about copies.";
            return true;
        });
    }

    private void EnsureThread()
    {
        lock (_ready)
        {
            if (_thread is not null)
                return;
            _thread = new Thread(Loop) { IsBackground = true, Name = "Clipboard" };
            _thread.SetApartmentState(ApartmentState.STA);
            _thread.Start();
        }

        _ready.Wait();
    }

    private void Loop()
    {
        _current = this;
        fixed (char* name = "OddClipboardListener")
        {
            var type = new Win32.WindowClass { Size = sizeof(Win32.WindowClass), Procedure = &Receive, Instance = Win32.GetModuleHandleW(0), ClassName = name };
            Win32.RegisterClassExW(ref type);
            _window = Win32.CreateWindowExW(0, "OddClipboardListener", null, 0, 0, 0, 0, 0, Win32.MessageOnly, 0, type.Instance, 0);
        }

        _ownFormat = Win32.RegisterClipboardFormatW(WindowsFormats.Own);
        _ready.Set();
        while (_window != 0 && Win32.GetMessageW(out var message, 0, 0, 0) > 0)
            Win32.DispatchMessageW(ref message);
    }

    [UnmanagedCallersOnly]
    private static nint Receive(nint window, uint message, nint w, nint l)
    {
        if (_current is { } self)
        {
            switch (message)
            {
                case Win32.ClipboardUpdate:
                    self.Notice();
                    return 0;
                case Win32.Timer when w == ReadTimer:
                    self.ReadNow();
                    return 0;
                case Win32.App:
                    while (self._work.TryDequeue(out var work))
                        work();
                    return 0;
                case Win32.Destroy:
                    Win32.PostQuitMessage(0);
                    return 0;
            }
        }

        return Win32.DefWindowProcW(window, message, w, l);
    }

    /// <summary>One copy is announced several times while a program adds one form after the other. The first starts a short wait.</summary>
    private void Notice()
    {
        if (_waiting)
            return;
        _waiting = true;
        _attempts = 0;
        // The program in front, for those that copy without saying who they are.
        _foreground = Win32.ProgramOf(Win32.GetForegroundWindow());
        Win32.SetTimer(_window, ReadTimer, 40, 0);
    }

    private void ReadNow()
    {
        Win32.KillTimer(_window, ReadTimer);
        uint number = Win32.GetClipboardSequenceNumber();
        if (number == _lastSeen)
        {
            _waiting = false;
            return;
        }

        // Another program has it open. They are done after a moment, and until then nothing else may wait here.
        if (!Win32.OpenClipboard(_window))
        {
            if (++_attempts < 40)
                Win32.SetTimer(_window, ReadTimer, (uint)Math.Min(20 * _attempts, 250), 0);
            else
                _waiting = false;
            return;
        }

        _waiting = false;
        ClipSnapshot? snapshot;
        try
        {
            Func<ClipSnapshot> finish;
            try
            {
                finish = Read();
                _lastSeen = number;
            }
            finally
            {
                Win32.CloseClipboard();
            }

            snapshot = finish();
        }
        catch (Exception ex)
        {
            // Whatever a program puts there: it must not end this thread, and the app with it.
            _lastSeen = number;
            snapshot = new ClipSnapshot(new ClipContent([])) { WasTooLarge = ex is OutOfMemoryException or OverflowException, Failure = ex };
        }

        // It changed again while we were reading.
        if (Win32.GetClipboardSequenceNumber() != number)
            Notice();
        Copied?.Invoke(snapshot);
    }

    private Func<ClipSnapshot> Read()
    {
        var source = new Open();
        var nothing = new ClipContent([]);
        if (source.Formats.Any(format => format.Id == _ownFormat))
            return () => new ClipSnapshot(nothing) { IsOwn = true };
        string? owner = Win32.ProgramOf(Win32.GetClipboardOwner());
        bool remote = owner is not null && RemotePrograms.Contains(owner);
        string? app = owner is null or "svchost.exe" or "RuntimeBroker.exe" ? _foreground : owner;
        if (WindowsFormats.IsSecret(source))
            return () => new ClipSnapshot(nothing) { IsSecret = true, SourceApp = app };
        if (!Wants(app))
            return () => new ClipSnapshot(nothing) { SourceApp = app };
        var finish = WindowsFormats.Take(source, Largest, remote);
        return () =>
        {
            var (content, tooLarge) = finish();
            return new ClipSnapshot(content) { SourceApp = app, IsRemote = remote, WasTooLarge = tooLarge };
        };
    }

    public bool Write(ClipContent content, bool secret = false)
    {
        // Made ready before, so that the clipboard is only open for a moment.
        var formats = WindowsFormats.Write(content, secret);
        EnsureThread();
        return Run(() =>
        {
            if (!TryOpen())
                return false;
            try
            {
                if (!Win32.EmptyClipboard())
                    return false;
                bool any = false;
                foreach (var (id, name, data) in formats)
                {
                    uint format = name is null ? id : Win32.RegisterClipboardFormatW(name);
                    nint memory = format == 0 ? 0 : Win32.GlobalAlloc(2, (nuint)data.Length);
                    if (memory == 0)
                        continue;
                    data.CopyTo(new Span<byte>(Win32.GlobalLock(memory), data.Length));
                    Win32.GlobalUnlock(memory);
                    // From then on it belongs to Windows.
                    if (Win32.SetClipboardData(format, memory) == 0)
                        Win32.GlobalFree(memory);
                    else
                        any |= name != WindowsFormats.Own;
                }

                return any;
            }
            finally
            {
                Win32.CloseClipboard();
                _lastSeen = Win32.GetClipboardSequenceNumber();
            }
        });
    }

    public ClipText ReadText()
    {
        EnsureThread();
        return Run(() =>
        {
            if (!TryOpen())
                return default;
            try
            {
                var there = new Open();
                return new ClipText(there.Get(WindowsFormats.UnicodeText, 16 << 20, out _) is { } data ? WindowsFormats.ReadText(data) : null, WindowsFormats.IsSecret(there));
            }
            finally
            {
                Win32.CloseClipboard();
            }
        });
    }

    /// <summary>Somebody is waiting for this one, so it only tries for a second.</summary>
    private bool TryOpen()
    {
        for (int attempt = 0; attempt < 25; attempt++)
        {
            if (Win32.OpenClipboard(_window))
                return true;
            Thread.Sleep(Math.Min(5 + attempt * 5, 50));
        }

        return false;
    }

    private T? Run<T>(Func<T> work)
    {
        if (_window == 0)
            return default;
        using var done = new ManualResetEventSlim();
        T? result = default;
        _work.Enqueue(() =>
        {
            try { result = work(); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Trace.TraceError(ex.ToString()); }
            finally { try { done.Set(); } catch (ObjectDisposedException) { } }
        });
        Win32.PostMessageW(_window, Win32.App, 0, 0);
        return done.Wait(TimeSpan.FromSeconds(5)) ? result : default;
    }

    public void Dispose()
    {
        if (_window == 0)
            return;
        Run(() =>
        {
            if (_listens)
                Win32.RemoveClipboardFormatListener(_window);
            nint window = _window;
            _window = 0;
            return Win32.DestroyWindow(window);
        });
    }

    /// <summary>The clipboard while it is open on this thread.</summary>
    private sealed class Open : WindowsFormats.ISource
    {
        public Open()
        {
            var formats = new List<(uint, string?)>();
            char* letters = stackalloc char[256];
            for (uint id = Win32.EnumClipboardFormats(0); id != 0 && formats.Count < 512; id = Win32.EnumClipboardFormats(id))
            {
                int length = id >= 0xC000 ? Win32.GetClipboardFormatNameW(id, letters, 256) : 0;
                formats.Add((id, length > 0 ? new string(letters, 0, length) : null));
            }

            Formats = formats;
        }

        public IReadOnlyList<(uint Id, string? Name)> Formats { get; }

        public byte[]? Get(uint id, long largest, out bool tooLarge)
        {
            tooLarge = false;
            nint memory = Win32.GetClipboardData(id);
            if (memory == 0)
                return null;
            nuint size = Win32.GlobalSize(memory);
            if (size == 0)
                return null;
            if (size > (nuint)Math.Min(largest, Array.MaxLength))
            {
                tooLarge = true;
                return null;
            }

            byte* start = Win32.GlobalLock(memory);
            if (start == null)
                return null;
            try
            {
                return new ReadOnlySpan<byte>(start, (int)size).ToArray();
            }
            finally
            {
                Win32.GlobalUnlock(memory);
            }
        }
    }
}
