using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace OddClipboard.Platform.Linux;

/// <summary>
/// The clipboard on Wayland, for desktops that let clipboard programs see it: KDE Plasma, Sway, Hyprland, COSMIC, niri
/// and others. GNOME does not. It speaks to the desktop directly, so it needs no library.
/// See https://wayland.app/protocols/ext-data-control-v1.
/// </summary>
internal sealed unsafe class WaylandClipboard : IClipboard
{
    private const uint Display = 1, Registry = 2, FirstOfServer = 0xFF000000;
    private readonly ConcurrentQueue<Action> _work = new();
    private readonly Dictionary<uint, List<string>> _offers = [];
    private readonly Dictionary<uint, List<(string Name, byte[] Data)>> _sources = [];
    private readonly Dictionary<uint, Action> _callbacks = [];
    private readonly Queue<int> _files = new();
    private readonly List<byte> _incoming = [];
    private readonly List<(byte[] Data, int File)> _outgoing = [];
    private Thread? _thread;
    private int _socket, _wakeRead, _wakeWrite;
    private uint _next = 3, _seat, _manager, _device, _keyboards, _keyboard, _selection;
    private volatile bool _stops, _isClosed;
    private bool _listens, _hasKeyboard;
    private string? _error;

    public event Action<ClipSnapshot>? Copied;
    public Func<string?, bool> Wants { get; set; } = _ => true;
    public long Largest { get; set; } = 64 << 20;
    public string? Problem { get; private set; }
    public bool KnowsPrograms => false;

    /// <summary>Whether it can press keys in other programs, too.</summary>
    public bool HasKeyboard => _keyboards != 0;

    /// <summary>Null when this is not Wayland, or the desktop does not let clipboard programs in.</summary>
    public static WaylandClipboard? Open()
    {
        string name = Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is { Length: > 0 } display ? display : "wayland-0";
        string path = Path.IsPathRooted(name) ? name : Path.Combine(Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") ?? "/run/user/0", name);
        if (!File.Exists(path))
            return null;
        var clipboard = new WaylandClipboard();
        if (clipboard.Connect(path))
            return clipboard;
        clipboard.Close();
        return null;
    }

    private bool Connect(string path)
    {
        _socket = Libc.socket(1, 1 | Libc.CloseOnExec, 0);
        var address = new byte[110];
        address[0] = 1;
        var name = Encoding.UTF8.GetBytes(path);
        if (_socket < 0 || name.Length > 107)
            return false;
        name.CopyTo(address, 2);
        fixed (byte* start = address)
            if (Libc.connect(_socket, start, (uint)(name.Length + 3)) != 0)
                return false;
        Send(Display, 1, new Message().Number(Registry));
        if (!Roundtrip() || _seat == 0 || _manager == 0)
            return false;
        _device = _next++;
        Send(_manager, 1, new Message().Number(_device).Number(_seat));
        if (!Roundtrip())
            return false;
        (_wakeRead, _wakeWrite) = Libc.Pipe(Libc.CloseOnExec | Libc.NonBlocking);
        _thread = new Thread(Loop) { IsBackground = true, Name = "Clipboard" };
        _thread.Start();
        return true;
    }

    // What happens on the thread of the clipboard

    private void Loop()
    {
        var items = stackalloc Libc.PollItem[2];
        var drain = stackalloc byte[64];
        while (!_stops && _error is null)
        {
            while (_work.TryDequeue(out var work))
                work();
            Flush();
            items[0] = new Libc.PollItem { File = _socket, Wanted = 1 };
            items[1] = new Libc.PollItem { File = _wakeRead, Wanted = 1 };
            Libc.poll(items, 2, -1);
            if (items[1].Got != 0)
                while (Libc.read(_wakeRead, drain, 64) > 0) { }
            if (items[0].Got != 0 && !Receive())
                break;
        }

        _isClosed = true;
        if (!_stops)
            Problem = "The desktop closed the connection to the clipboard. Start OddClipboard again." + (_error is null ? "" : " (" + _error + ")");
        Close();
    }

    private bool Roundtrip()
    {
        bool done = false;
        uint callback = _next++;
        _callbacks[callback] = () => done = true;
        Send(Display, 0, new Message().Number(callback));
        Flush();
        long end = Environment.TickCount64 + 5000;
        while (!done && _error is null && Environment.TickCount64 < end)
        {
            var item = new Libc.PollItem { File = _socket, Wanted = 1 };
            if (Libc.poll(&item, 1, 1000) > 0 && !Receive())
                return false;
        }

        return done;
    }

    private void Handle(uint sender, int code, ReadOnlySpan<byte> body)
    {
        var reader = new Reader(body);
        if (sender == Display)
        {
            if (code == 0)
            {
                uint which = reader.Number();
                _error = $"{which}: {reader.Number()} {reader.Text()}";
            }

            return;
        }

        if (sender == Registry)
        {
            if (code != 0)
                return;
            uint name = reader.Number();
            string type = reader.Text();
            uint version = reader.Number();
            switch (type)
            {
                case "wl_seat" when _seat == 0:
                    _seat = Bind(name, type, 1);
                    break;
                case "ext_data_control_manager_v1":
                    // The newer of the two, and the same but for its name.
                    _manager = Bind(name, type, 1);
                    _isStandard = true;
                    break;
                case "zwlr_data_control_manager_v1" when !_isStandard:
                    _manager = Bind(name, type, Math.Min(version, 2));
                    break;
                case "zwp_virtual_keyboard_manager_v1":
                    _keyboards = Bind(name, type, 1);
                    break;
            }

            return;
        }

        if (_callbacks.Remove(sender, out var callback))
            callback();
        else if (sender == _seat)
        {
            if (code == 0)
                _hasKeyboard = (reader.Number() & 2) != 0;
        }
        else if (sender == _device)
        {
            uint offer = reader.Number();
            switch (code)
            {
                case 0:
                    _offers[offer] = [];
                    break;
                case 1:
                    Forget(_selection);
                    _selection = offer;
                    try
                    {
                        if (offer != 0 && _listens)
                            ReadNow(offer);
                    }
                    catch (Exception ex)
                    {
                        Copied?.Invoke(new ClipSnapshot(new ClipContent([])) { Failure = ex });
                    }

                    break;
                case 3: // the middle mouse button's
                    Forget(offer);
                    break;
            }
        }
        else if (_offers.TryGetValue(sender, out var names))
        {
            if (code == 0)
                names.Add(reader.Text());
        }
        else if (_sources.TryGetValue(sender, out var formats))
        {
            if (code == 0)
            {
                string wanted = reader.Text();
                int file = _files.TryDequeue(out int next) ? next : -1;
                var data = formats.FirstOrDefault(format => format.Name == wanted).Data ?? [];
                // Someone who reads slowly must not hold up everyone else.
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    if (file < 0)
                        return;
                    Libc.WriteAll(file, data);
                    Libc.close(file);
                });
            }
            else
            {
                _sources.Remove(sender);
                Send(sender, 1, new Message());
            }
        }
    }

    private bool _isStandard;

    private uint Bind(uint name, string type, uint version)
    {
        uint id = _next++;
        Send(Registry, 0, new Message().Number(name).Text(type).Number(version).Number(id));
        return id;
    }

    private void Forget(uint offer)
    {
        if (offer != 0 && _offers.Remove(offer))
            Send(offer, 1, new Message());
    }

    private void ReadNow(uint offer)
    {
        var names = _offers.GetValueOrDefault(offer) ?? [];
        var nothing = new ClipContent([]);
        if (names.Contains(LinuxFormats.Own))
        {
            Copied?.Invoke(new ClipSnapshot(nothing) { IsOwn = true });
            return;
        }

        if (LinuxFormats.IsSecret(names, name => Ask(offer, name, 4096, out _)))
        {
            Copied?.Invoke(new ClipSnapshot(nothing) { IsSecret = true });
            return;
        }

        if (!Wants(null))
            return;
        bool tooLarge = false;
        var content = LinuxFormats.Read(names, name =>
        {
            var data = Ask(offer, name, Largest, out bool over);
            tooLarge |= over;
            return data;
        }, Largest);
        Copied?.Invoke(new ClipSnapshot(content) { WasTooLarge = tooLarge });
    }

    private byte[]? Ask(uint offer, string name, long largest, out bool tooLarge)
    {
        var (read, write) = Libc.Pipe();
        Send(offer, 0, new Message().Text(name), write);
        Flush();
        try
        {
            return Libc.ReadAll(read, largest, 3000, out tooLarge);
        }
        finally
        {
            Libc.close(read);
        }
    }

    // What others call

    public void Start() => Run(() =>
    {
        _listens = true;
        return true;
    });

    public bool Write(ClipContent content, bool secret = false) => Run(() =>
    {
        uint source = _next++;
        _sources[source] = LinuxFormats.Write(content, secret);
        Send(_manager, 0, new Message().Number(source));
        foreach (var (name, _) in _sources[source])
            Send(source, 0, new Message().Text(name));
        Send(_device, 0, new Message().Number(source));
        Flush();
        return _error is null;
    });

    public ClipText ReadText() => Run(() =>
    {
        var names = _offers.GetValueOrDefault(_selection) ?? [];
        // Asking ourselves would wait for this very thread.
        if (names.Contains(LinuxFormats.Own) && _sources.Count > 0)
        {
            var last = _sources.MaxBy(source => source.Key).Value;
            return new ClipText(last.FirstOrDefault(format => format.Name == "UTF8_STRING").Data is { } own ? Encoding.UTF8.GetString(own) : null,
                LinuxFormats.IsSecret([.. last.Select(format => format.Name)], name => last.FirstOrDefault(format => format.Name == name).Data));
        }

        return names.Count == 0 ? default : new ClipText(LinuxFormats.Read(names, name => Ask(_selection, name, 16 << 20, out _), 16 << 20).Text, LinuxFormats.IsSecret(names, name => Ask(_selection, name, 4096, out _)));
    });

    /// <summary>Presses Ctrl+V on a keyboard of our own that has only one letter.</summary>
    public bool Press(bool shift) => Run(() =>
    {
        if (_keyboards == 0)
            return false;
        if (_keyboard == 0)
        {
            // GTK overlooks the last key when it looks for shortcuts, so a second one that does nothing comes after it.
            const string map = """
                xkb_keymap {
                xkb_keycodes "(unnamed)" { minimum = 8; maximum = 10; <K1> = 9; <K2> = 10; };
                xkb_types "(unnamed)" { include "complete" };
                xkb_compatibility "(unnamed)" { include "complete" };
                xkb_symbols "(unnamed)" { key <K1> {[ v, V ]}; key <K2> {[ VoidSymbol ]}; };
                };
                """;
            var data = Encoding.UTF8.GetBytes(map + "\0");
            int file = Libc.memfd_create("oddclipboard-keys", 1);
            if (file < 0)
                return false;
            Libc.WriteAll(file, data);
            _keyboard = _next++;
            Send(_keyboards, 0, new Message().Number(_seat).Number(_keyboard));
            Send(_keyboard, 0, new Message().Number(1).Number((uint)data.Length), file);
            // Where it is the first keyboard, programs only start to listen to one now.
            Flush();
            Thread.Sleep(_hasKeyboard ? 50 : 1000);
        }

        uint time = (uint)Environment.TickCount64;
        const uint controlBit = 4, shiftBit = 1;
        Send(_keyboard, 2, new Message().Number(controlBit | (shift ? shiftBit : 0)).Number(0).Number(0).Number(0));
        Send(_keyboard, 1, new Message().Number(time).Number(1).Number(1));
        Send(_keyboard, 1, new Message().Number(time + 1).Number(1).Number(0));
        Send(_keyboard, 2, new Message().Number(0).Number(0).Number(0).Number(0));
        Flush();
        return _error is null;
    });

    private T? Run<T>(Func<T> work)
    {
        if (_stops || _isClosed || _error is not null)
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
        for (int i = 0; i < 80 && !_isClosed; i++)
            if (done.Task.Wait(100))
                return done.Task.Result;
        return default;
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

    private void Close()
    {
        foreach (int file in (int[])[_socket, _wakeRead, _wakeWrite])
            if (file > 0)
                Libc.close(file);
        _socket = _wakeRead = _wakeWrite = 0;
    }

    // The language of Wayland: who, what and how long, then the values, all in units of four bytes

    private sealed class Message
    {
        public List<byte> Body { get; } = [];

        public Message Number(uint value)
        {
            Span<byte> bytes = stackalloc byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
            Body.AddRange(bytes);
            return this;
        }

        public Message Text(string text)
        {
            var bytes = Encoding.UTF8.GetBytes(text + "\0");
            Number((uint)bytes.Length);
            Body.AddRange(bytes);
            while (Body.Count % 4 != 0)
                Body.Add(0);
            return this;
        }
    }

    private ref struct Reader(ReadOnlySpan<byte> body)
    {
        private ReadOnlySpan<byte> _left = body;

        public uint Number()
        {
            if (_left.Length < 4)
                return 0;
            uint value = BinaryPrimitives.ReadUInt32LittleEndian(_left);
            _left = _left[4..];
            return value;
        }

        public string Text()
        {
            int length = (int)Number();
            if (length <= 0 || length > _left.Length)
                return "";
            var text = Encoding.UTF8.GetString(_left[..(length - 1)]);
            _left = _left[Math.Min(_left.Length, (length + 3) / 4 * 4)..];
            return text;
        }
    }

    /// <param name="file">Goes along, and is closed here afterwards.</param>
    private void Send(uint target, int code, Message message, int file = -1)
    {
        var data = new byte[8 + message.Body.Count];
        BinaryPrimitives.WriteUInt32LittleEndian(data, target);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), (uint)data.Length << 16 | (uint)code);
        message.Body.CopyTo(data, 8);
        _outgoing.Add((data, file));
    }

    private void Flush()
    {
        var control = stackalloc byte[24];
        foreach (var (data, file) in _outgoing)
        {
            fixed (byte* start = data)
                for (int at = 0; at < data.Length;)
                {
                    var part = new Libc.Part { Start = start + at, Length = (nuint)(data.Length - at) };
                    var header = new Libc.Header { Parts = &part, PartCount = 1 };
                    if (file >= 0 && at == 0)
                    {
                        *(nuint*)control = 20;
                        ((int*)control)[2] = 1; // of the socket
                        ((int*)control)[3] = 1; // files
                        ((int*)control)[4] = file;
                        ((int*)control)[5] = 0;
                        header.Control = control;
                        header.ControlLength = 24;
                    }

                    nint sent = Libc.sendmsg(_socket, &header, 0x4000);
                    if (sent <= 0)
                    {
                        _error ??= "It does not answer.";
                        break;
                    }

                    at += (int)sent;
                }

            if (file >= 0)
                Libc.close(file);
        }

        _outgoing.Clear();
    }

    private bool Receive()
    {
        var data = stackalloc byte[4096];
        var control = stackalloc byte[256];
        var part = new Libc.Part { Start = data, Length = 4096 };
        var header = new Libc.Header { Parts = &part, PartCount = 1, Control = control, ControlLength = 256 };
        nint count = Libc.recvmsg(_socket, &header, 0x40000000);
        if (count <= 0)
            return false;
        for (nuint at = 0; at + 16 <= header.ControlLength;)
        {
            nuint length = *(nuint*)(control + at);
            if (length < 16)
                break;
            if (((int*)(control + at))[2] == 1 && ((int*)(control + at))[3] == 1)
                for (nuint file = 16; file + 4 <= length; file += 4)
                    _files.Enqueue(*(int*)(control + at + file));
            at += (length + 7) & ~(nuint)7;
        }

        _incoming.AddRange(new ReadOnlySpan<byte>(data, (int)count));
        int start = 0;
        while (_incoming.Count - start >= 8)
        {
            var all = CollectionsMarshal.AsSpan(_incoming)[start..];
            uint sender = BinaryPrimitives.ReadUInt32LittleEndian(all), about = BinaryPrimitives.ReadUInt32LittleEndian(all[4..]);
            int size = (int)(about >> 16);
            if (size < 8 || all.Length < size)
                break;
            var body = all[8..size].ToArray();
            start += size;
            Handle(sender, (int)(about & 0xFFFF), body);
        }

        _incoming.RemoveRange(0, start);
        return _error is null;
    }
}
