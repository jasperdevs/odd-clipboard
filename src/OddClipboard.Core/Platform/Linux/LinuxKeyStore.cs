using Tmds.DBus.Protocol;

namespace OddClipboard.Platform.Linux;

/// <summary>
/// The key in the keyring of the desktop: GNOME's, KDE's wallet or any other that speaks the same language. Desktops
/// without one get a file only the user can read, and the settings say so.
/// </summary>
internal sealed class LinuxKeyStore(string folder) : IKeyStore
{
    private const string Service = "org.freedesktop.secrets", Root = "/org/freedesktop/secrets", Prefix = "org.freedesktop.Secret.";
    private static readonly Dictionary<string, string> About = new() { ["application"] = "com.jasperdevs.oddclipboard", ["what"] = "history key" };
    private readonly FileKeyStore _file = new(Path.Combine(folder, "history.key"));

    /// <summary>Says that the key is in the keyring, so that a keyring that is only away for now is not taken for an empty one.</summary>
    private readonly string _mark = Path.Combine(folder, "key-in-keyring");

    public KeyPlace Place { get; private set; } = KeyPlace.System;

    /// <summary>Why the keyring is not used. For the log.</summary>
    public string? Problem { get; private set; }

    public byte[]? Load()
    {
        if (_file.Load() is { } inFile)
        {
            Place = KeyPlace.File;
            return inFile;
        }

        bool expected = File.Exists(_mark);
        try
        {
            return Wait(FindAsync, TimeSpan.FromSeconds(expected ? 120 : 20));
        }
        catch (Exception ex) when (ex is DBusExceptionBase or IOException or TimeoutException or OperationCanceledException or InvalidOperationException)
        {
            return expected ? throw new KeyUnavailableException("The keyring does not answer.", ex) : null;
        }
    }

    public void Save(byte[] key)
    {
        try
        {
            if (Wait(() => StoreAsync(key), TimeSpan.FromSeconds(120)) && Wait(FindAsync, TimeSpan.FromSeconds(20)) is { } saved && saved.AsSpan().SequenceEqual(key))
            {
                Place = KeyPlace.System;
                File.WriteAllText(_mark, "");
                return;
            }
        }
        catch (Exception ex) when (ex is DBusExceptionBase or IOException or TimeoutException or OperationCanceledException or InvalidOperationException)
        {
            Problem = ex.GetType().Name + ": " + ex.Message;
        }

        Place = KeyPlace.File;
        _file.Save(key);
    }

    private static T Wait<T>(Func<Task<T>> work, TimeSpan timeout)
    {
        var task = Task.Run(work);
        try
        {
            return task.Wait(timeout) ? task.Result : throw new TimeoutException();
        }
        catch (AggregateException ex)
        {
            throw ex.InnerException is DBusExceptionBase or IOException or OperationCanceledException or InvalidOperationException ? ex.InnerException : new InvalidOperationException(ex.InnerException?.Message, ex);
        }
    }

    private delegate void Write(ref MessageWriter writer);

    private static MessageBuffer Compose(DBusConnection bus, string path, string type, string method, string? signature, Write? write)
    {
        var writer = bus.GetMessageWriter();
        try
        {
            writer.WriteMethodCallHeader(Service, path, type, method, signature);
            write?.Invoke(ref writer);
            return writer.CreateMessage();
        }
        finally
        {
            writer.Dispose();
        }
    }

    private static void WriteAbout(ref MessageWriter writer)
    {
        var start = writer.WriteDictionaryStart();
        foreach (var (name, value) in About)
        {
            writer.WriteDictionaryEntryStart();
            writer.WriteString(name);
            writer.WriteString(value);
        }

        writer.WriteDictionaryEnd(start);
    }

    private static async Task<(DBusConnection Bus, string Session)> OpenAsync()
    {
        if (DBusAddress.Session is not { Length: > 0 } address)
            throw new InvalidOperationException("There is no session bus.");
        var bus = new DBusConnection(address);
        await bus.ConnectAsync();
        // The bus itself is only between programs of this user, so the key goes over it as it is.
        string session = await bus.CallMethodAsync(Compose(bus, Root, Prefix + "Service", "OpenSession", "sv", static (ref MessageWriter writer) =>
        {
            writer.WriteString("plain");
            writer.WriteVariant(VariantValue.String(""));
        }), static (message, _) =>
        {
            var reader = message.GetBodyReader();
            reader.ReadVariantValue();
            return reader.ReadObjectPathAsString();
        }, null);
        return (bus, session);
    }

    private static async Task<byte[]?> FindAsync()
    {
        var (bus, session) = await OpenAsync();
        using (bus)
        {
            var (open, locked) = await bus.CallMethodAsync(Compose(bus, Root, Prefix + "Service", "SearchItems", "a{ss}", static (ref MessageWriter writer) => WriteAbout(ref writer)), static (message, _) =>
            {
                var reader = message.GetBodyReader();
                return (reader.ReadArrayOfObjectPath(), reader.ReadArrayOfObjectPath());
            }, null);
            string? item = open.Length > 0 ? open[0].ToString() : null;
            if (item is null && locked.Length > 0)
            {
                item = locked[0].ToString();
                await UnlockAsync(bus, item);
            }

            if (item is null)
                return null;
            var secret = await bus.CallMethodAsync(Compose(bus, item, Prefix + "Item", "GetSecret", "o", (ref MessageWriter writer) => writer.WriteObjectPath(session)), static (message, _) =>
            {
                var reader = message.GetBodyReader();
                reader.AlignStruct();
                reader.ReadObjectPathAsString();
                reader.ReadArrayOfByte();
                return reader.ReadArrayOfByte();
            }, null);
            return Convert.FromBase64String(System.Text.Encoding.ASCII.GetString(secret)) is { Length: 32 } key ? key : null;
        }
    }

    private static async Task<bool> StoreAsync(byte[] key)
    {
        var (bus, session) = await OpenAsync();
        using (bus)
        {
            const string place = "/org/freedesktop/secrets/aliases/default";
            await UnlockAsync(bus, place);
            var secret = System.Text.Encoding.ASCII.GetBytes(Convert.ToBase64String(key));
            string prompt = await bus.CallMethodAsync(Compose(bus, place, Prefix + "Collection", "CreateItem", "a{sv}(oayays)b", (ref MessageWriter writer) =>
            {
                var properties = writer.WriteDictionaryStart();
                writer.WriteDictionaryEntryStart();
                writer.WriteString(Prefix + "Item.Label");
                writer.WriteVariant(VariantValue.String("OddClipboard history"));
                writer.WriteDictionaryEntryStart();
                writer.WriteString(Prefix + "Item.Attributes");
                writer.WriteSignature("a{ss}");
                WriteAbout(ref writer);
                writer.WriteDictionaryEnd(properties);
                writer.WriteStructureStart();
                writer.WriteObjectPath(session);
                writer.WriteArray(Array.Empty<byte>());
                writer.WriteArray(secret);
                writer.WriteString("text/plain");
                writer.WriteBool(true);
            }), static (message, _) =>
            {
                var reader = message.GetBodyReader();
                reader.ReadObjectPathAsString();
                return reader.ReadObjectPathAsString();
            }, null);
            return await AnswerAsync(bus, prompt);
        }
    }

    private static async Task UnlockAsync(DBusConnection bus, string item)
    {
        string prompt = await bus.CallMethodAsync(Compose(bus, Root, Prefix + "Service", "Unlock", "ao", (ref MessageWriter writer) => writer.WriteArray(new[] { new ObjectPath(item) })), static (message, _) =>
        {
            var reader = message.GetBodyReader();
            reader.ReadArrayOfObjectPath();
            return reader.ReadObjectPathAsString();
        }, null);
        if (!await AnswerAsync(bus, prompt))
            throw new InvalidOperationException("The keyring stayed locked.");
    }

    /// <summary>The keyring asks for its password by itself. False when the user closed the question.</summary>
    private static async Task<bool> AnswerAsync(DBusConnection bus, string prompt)
    {
        if (prompt is "/" or "")
            return true;
        var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var watching = await bus.WatchSignalAsync(Service, prompt, Prefix + "Prompt", "Completed", static (message, _) => message.GetBodyReader().ReadBool(), (Notification<bool> dismissed) =>
        {
            if (dismissed.HasValue)
                answer.TrySetResult(!dismissed.Value);
            else if (dismissed.IsCompletion)
                answer.TrySetException(dismissed.Exception);
        }, ObserverFlags.EmitOnConnectionClosed, false);
        await bus.CallMethodAsync(Compose(bus, prompt, Prefix + "Prompt", "Prompt", "s", static (ref MessageWriter writer) => writer.WriteString("")));
        return await answer.Task;
    }
}
