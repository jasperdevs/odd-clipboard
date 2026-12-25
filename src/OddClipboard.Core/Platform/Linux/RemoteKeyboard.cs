using Tmds.DBus.Protocol;

namespace OddClipboard.Platform.Linux;

/// <summary>
/// Presses keys on GNOME and KDE with Wayland, which only let a program do that after the user agreed. The answer is
/// kept, so it is one question. See https://flatpak.github.io/xdg-desktop-portal.
/// </summary>
internal sealed class RemoteKeyboard(Func<string?> permission, Action<string?> keepPermission)
{
    private const string Service = "org.freedesktop.portal.Desktop", Root = "/org/freedesktop/portal/desktop", Prefix = "org.freedesktop.portal.";
    private DBusConnection? _bus;
    private string? _session;
    private int _token;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public string? Problem { get; private set; }
    public bool IsOpen => _session is not null;

    /// <summary>Whether it would work without a question.</summary>
    public bool HasPermission => IsOpen || permission() is not null;

    private delegate void Write(ref MessageWriter writer);

    private MessageBuffer Compose(string type, string method, string signature, Write write, string service = Service, string path = Root)
    {
        var writer = _bus!.GetMessageWriter();
        try
        {
            writer.WriteMethodCallHeader(service, path, type, method, signature);
            write(ref writer);
            return writer.CreateMessage();
        }
        finally
        {
            writer.Dispose();
        }
    }

    private async Task<Dictionary<string, VariantValue>?> Request(string method, string signature, Write before, Dictionary<string, VariantValue> options)
    {
        string token = "oddclipboard" + ++_token, path = $"{Root}/request/{_bus!.UniqueName![1..].Replace('.', '_')}/{token}";
        options["handle_token"] = token;
        var answer = new TaskCompletionSource<(uint Code, Dictionary<string, VariantValue> Results)>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var watching = await _bus.WatchSignalAsync(Service, path, Prefix + "Request", "Response", static (message, _) =>
        {
            var reader = message.GetBodyReader();
            return (reader.ReadUInt32(), reader.ReadDictionaryOfStringToVariantValue());
        }, (Notification<(uint, Dictionary<string, VariantValue>)> response) =>
        {
            if (response.HasValue)
                answer.TrySetResult(response.Value);
            else if (response.IsCompletion)
                answer.TrySetException(response.Exception);
        }, ObserverFlags.EmitOnReaderFailed | ObserverFlags.EmitOnConnectionClosed, false);
        await _bus.CallMethodAsync(Compose(Prefix + "RemoteDesktop", method, signature, (ref MessageWriter writer) =>
        {
            before(ref writer);
            writer.WriteDictionary(options);
        }));
        var (code, results) = await answer.Task.WaitAsync(TimeSpan.FromMinutes(2));
        return code == 0 ? results : null;
    }

    /// <summary>Shows the question of the desktop the first time. False when the user said no, or there is no such thing here.</summary>
    public async Task<bool> OpenAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (_session is not null)
                return true;
            if (_bus is null)
            {
                if (DBusAddress.Session is not { Length: > 0 } address)
                    return false;
                var bus = new DBusConnection(address);
                await bus.ConnectAsync();
                _bus = bus;
                try
                {
                    // Otherwise the desktop has to guess which program is asking.
                    await _bus.CallMethodAsync(Compose("org.freedesktop.host.portal.Registry", "Register", "sa{sv}", static (ref MessageWriter writer) =>
                    {
                        writer.WriteString("com.jasperdevs.oddclipboard");
                        writer.WriteDictionary(new Dictionary<string, VariantValue>());
                    }));
                }
                catch (DBusExceptionBase) { } // older ones don't have it
            }

            var opened = await Request("CreateSession", "a{sv}", static (ref MessageWriter _) => { }, new() { ["session_handle_token"] = "oddclipboard" + ++_token });
            if (opened is null || !opened.TryGetValue("session_handle", out var handle))
                return false;
            string session = handle.Type == VariantValueType.ObjectPath ? handle.GetObjectPathAsString() : handle.GetString();
            const uint keyboard = 1, untilTakenBack = 2;
            var options = new Dictionary<string, VariantValue> { ["types"] = keyboard, ["persist_mode"] = untilTakenBack };
            if (permission() is { } token)
                options["restore_token"] = token;
            if (await Request("SelectDevices", "oa{sv}", (ref MessageWriter writer) => writer.WriteObjectPath(session), options) is null)
                return false;
            if (await Request("Start", "osa{sv}", (ref MessageWriter writer) =>
                {
                    writer.WriteObjectPath(session);
                    writer.WriteString("");
                }, []) is not { } started)
            {
                keepPermission(null);
                return false;
            }

            // Each answer is only good once, and comes with the next one.
            keepPermission(started.TryGetValue("restore_token", out var next) ? next.GetString() : null);
            await _bus.WatchSignalAsync(Service, session, Prefix + "Session", "Closed", static (_, _) => true, (Notification<bool> _) => _session = null, ObserverFlags.None, false);
            _session = session;
            return true;
        }
        catch (Exception ex) when (ex is DBusExceptionBase or IOException or TimeoutException or InvalidOperationException)
        {
            Problem = ex.Message;
            return false;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> PressAsync(bool shift)
    {
        if (_session is not { } session)
            return false;
        // As the letter, so that it is a V on every keyboard.
        const int control = 0xFFE3, shiftKey = 0xFFE1, v = 0x76;
        async Task Key(int symbol, uint down) => await _bus!.CallMethodAsync(Compose(Prefix + "RemoteDesktop", "NotifyKeyboardKeysym", "oa{sv}iu", (ref MessageWriter writer) =>
        {
            writer.WriteObjectPath(session);
            writer.WriteDictionary(new Dictionary<string, VariantValue>());
            writer.WriteInt32(symbol);
            writer.WriteUInt32(down);
        }));
        try
        {
            await Key(control, 1);
            if (shift)
                await Key(shiftKey, 1);
            await Key(v, 1);
            await Key(v, 0);
            if (shift)
                await Key(shiftKey, 0);
            await Key(control, 0);
            return true;
        }
        catch (Exception ex) when (ex is DBusExceptionBase or IOException)
        {
            _session = null;
            return false;
        }
    }
}
