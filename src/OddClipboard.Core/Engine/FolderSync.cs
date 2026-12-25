using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OddClipboard;

/// <summary>Why sharing did not work, in a sentence for the user.</summary>
public sealed class SyncProblem(string message) : Exception(message);

/// <summary>What is in a folder that someone chose for sharing.</summary>
public enum SyncFolderState { Missing, New, InUse }

/// <summary>
/// Shares the history between the computers of one person through a folder that all of them see, such as one of Dropbox,
/// OneDrive, Syncthing, or a network drive. Each copy is a file of its own, encrypted with a key made from a password, so
/// nobody who only has the folder can read anything, not even how often the same thing was copied elsewhere. There is no
/// account, and this never goes online by itself.
/// </summary>
/// <remarks>
/// "NAME.copy" is a copy, and "NAME.gone" says that somebody deleted it. The last change counts. What a computer only
/// forgot, because it got too old there, stays on the others.
/// </remarks>
public sealed partial class FolderSync : IDisposable
{
    private const string Inside = "OddClipboard", Marker = "shared.json", CopyEnd = ".copy", GoneEnd = ".gone";
    private const string KeyNote = "sync.key", StateNote = "sync.state";

    /// <summary>Larger ones stay where they are, because a folder like this is often small and slow.</summary>
    public const long Largest = 20L * 1024 * 1024;

    /// <summary>Only the newest copies, and whatever is meant to stay.</summary>
    internal const int Newest = 100;
    private static readonly TimeSpan CopiesStay = TimeSpan.FromDays(30), NewsStay = TimeSpan.FromDays(90), Often = TimeSpan.FromSeconds(30);

    private readonly History _history;
    private readonly SettingsFile _settings;
    private readonly Lock _work = new();
    private readonly Timer _timer;
    private FileSystemWatcher? _watcher;
    private Vault? _vault;
    private State _state = new();
    private bool _isDisposed;
    private string? _folder;

    public FolderSync(History history, SettingsFile settings)
    {
        (_history, _settings) = (history, settings);
        _timer = new Timer(_ => Quietly());
        _history.Unshared += Forgotten;
        _history.Changed += Soon;
        _settings.Changed += SettingsChanged;
        SettingsChanged();
    }

    /// <summary>What is wrong right now, or null.</summary>
    public string? Problem { get; private set; }

    /// <summary>When everything was the same on both sides the last time.</summary>
    public DateTime? Done { get; private set; }
    public bool IsOn => _settings.Current.SyncFolder is { Length: > 0 } && _vault is not null;

    /// <summary>Raised on any thread, after <see cref="Problem"/> or <see cref="Done"/> changed.</summary>
    public event Action? Changed;

    // What is remembered between two looks

    internal sealed class State
    {
        public Dictionary<string, Known> Files { get; set; } = [];

        /// <summary>Deleted here, and the folder does not know yet.</summary>
        public Dictionary<string, DateTime> Gone { get; set; } = [];
    }

    internal sealed class Known
    {
        public long Stamp { get; set; }
        public long Size { get; set; }

        /// <summary>The change that is in the file.</summary>
        public DateTime Modified { get; set; }
        public bool IsMine { get; set; }
    }

    internal sealed class About
    {
        public string? Title { get; set; }
        public string? Group { get; set; }
        public string? App { get; set; }
        public string? Words { get; set; }
        public string? Page { get; set; }
        public bool Pinned { get; set; }
        public bool Snippet { get; set; }
        public uint Modifiers { get; set; }
        public uint Key { get; set; }
        public DateTime Copied { get; set; }
        public DateTime Added { get; set; }
        public DateTime Modified { get; set; }
        public string[] Names { get; set; } = [];
        public int[] Sizes { get; set; } = [];
    }

    internal sealed class Mark
    {
        public int Version { get; set; }
        public byte[] Salt { get; set; } = [];
        public byte[] Check { get; set; } = [];
    }

    [JsonSerializable(typeof(State))]
    [JsonSerializable(typeof(About))]
    [JsonSerializable(typeof(Mark))]
    [JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault)]
    private sealed partial class Json : JsonSerializerContext;

    // Turning it on and off

    public static SyncFolderState Look(string folder) =>
        !Directory.Exists(folder) ? SyncFolderState.Missing : File.Exists(Path.Combine(folder, Inside, Marker)) ? SyncFolderState.InUse : SyncFolderState.New;

    /// <summary>With the password of the other computers, or a new one when this is the first.</summary>
    public void TurnOn(string folder, string password)
    {
        folder = Path.GetFullPath(folder);
        if (Look(folder) == SyncFolderState.Missing)
            throw new SyncProblem("This folder isn't there.");
        if (password.Length < 8)
            throw new SyncProblem("Use a password with 8 letters or more.");
        lock (_work)
        {
            string inside = Path.Combine(folder, Inside), marker = Path.Combine(inside, Marker);
            byte[] key;
            try
            {
                Directory.CreateDirectory(inside);
                if (File.Exists(marker))
                {
                    var there = JsonSerializer.Deserialize(File.ReadAllBytes(marker), Json.Default.Mark);
                    if (there is not { Version: 1 })
                        throw new SyncProblem("A newer version of OddClipboard uses this folder. Update this one first.");
                    key = KeyOf(password, there.Salt);
                    using var check = new Vault(key);
                    try
                    {
                        check.Open(there.Check, Marker);
                    }
                    catch (CryptographicException)
                    {
                        throw new SyncProblem("This is not the password of the other computers.");
                    }
                }
                else
                {
                    var salt = RandomNumberGenerator.GetBytes(16);
                    key = KeyOf(password, salt);
                    using var check = new Vault(key);
                    Write(marker, JsonSerializer.SerializeToUtf8Bytes(new Mark { Version = 1, Salt = salt, Check = check.Protect("OddClipboard"u8, Marker) }, Json.Default.Mark));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new SyncProblem("OddClipboard can't write to this folder.");
            }
            catch (JsonException)
            {
                throw new SyncProblem("The files of OddClipboard in this folder are damaged. Choose another folder.");
            }

            _state = new State();
            if (!_history.WriteNote(KeyNote, key) || !Remember())
                throw new SyncProblem("The history can't be written right now. Try again in a moment.");
            _vault?.Dispose();
            _vault = new Vault(key);
        }

        _settings.Change(all => all.SyncFolder = folder);
    }

    /// <summary>The copies stay, here and in the folder.</summary>
    public void TurnOff()
    {
        _settings.Change(all => all.SyncFolder = null);
        lock (_work)
        {
            _history.WriteNote(KeyNote, null);
            _history.WriteNote(StateNote, null);
        }
    }

    internal static byte[] KeyOf(string password, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password.Normalize(NormalizationForm.FormC)), salt, 600_000, HashAlgorithmName.SHA256, 32);

    private void SettingsChanged()
    {
        lock (_work)
        {
            string? folder = _settings.Current.SyncFolder;
            if (_isDisposed || folder == _folder && (folder is null || _vault is not null))
                return;
            _folder = folder;
            _watcher?.Dispose();
            _watcher = null;
            Problem = null;
            if (string.IsNullOrEmpty(folder))
            {
                _vault?.Dispose();
                (_vault, _state, Done) = (null, new State(), null);
                _timer.Change(Timeout.Infinite, Timeout.Infinite);
            }
            else
            {
                if (_vault is null && _history.ReadNote(KeyNote) is { Length: 32 } key)
                    _vault = new Vault(key);
                if (_vault is null)
                    Problem = "OddClipboard doesn't have the password of this folder anymore. Turn it off and on again.";
                try
                {
                    _state = _history.ReadNote(StateNote) is { } saved ? JsonSerializer.Deserialize(saved, Json.Default.State) ?? new State() : new State();
                }
                catch (JsonException)
                {
                    _state = new State();
                }

                _timer.Change(TimeSpan.FromMilliseconds(200), Often);
            }
        }

        Changed?.Invoke();
    }

    private bool Remember() => _history.WriteNote(StateNote, JsonSerializer.SerializeToUtf8Bytes(_state, Json.Default.State));

    // Looking again

    private void Forgotten(IReadOnlyList<string> names)
    {
        if (!IsOn)
            return;
        lock (_work)
        {
            foreach (var name in names)
                _state.Gone[name] = DateTime.UtcNow;
            Remember();
        }

        Soon();
    }

    /// <summary>Not at once: after one change the next often follows.</summary>
    private void Soon()
    {
        if (!_isDisposed && _settings.Current.SyncFolder is { Length: > 0 })
        {
            try { _timer.Change(TimeSpan.FromSeconds(1), Often); }
            catch (ObjectDisposedException) { }
        }
    }

    private void Quietly()
    {
        // Two at once would only wait for each other.
        if (!_work.TryEnter())
            return;
        string? before = Problem;
        var done = Done;
        try
        {
            Look();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            Problem = "OddClipboard can't use the shared folder right now. It tries again.";
        }
        finally
        {
            _work.Exit();
        }

        if (before != Problem || done is null != Done is null)
            Changed?.Invoke();
    }

    /// <summary>Everything that has to be done, now. Throws when it can't be.</summary>
    public void Now()
    {
        lock (_work)
            Look();
        Changed?.Invoke();
        if (Problem is { } problem)
            throw new SyncProblem(problem);
    }

    private static long StampOf(FileInfo file) => file.LastWriteTimeUtc.Ticks;

    private void Look()
    {
        if (_isDisposed || _vault is not { } vault || _folder is not { } chosen)
            return;
        string folder = Path.Combine(chosen, Inside);
        if (!File.Exists(Path.Combine(folder, Marker)))
        {
            // A drive that is not connected, or a program that has not brought it yet. Nothing may be deleted for that.
            Problem = Directory.Exists(chosen) ? "The shared folder is empty. If you emptied it, turn this off and on again." : "The shared folder isn't there right now. OddClipboard tries again.";
            return;
        }

        Watch(folder);
        var files = new DirectoryInfo(folder).EnumerateFiles().Where(file => file.Extension is CopyEnd or GoneEnd).ToDictionary(file => file.Name, StringComparer.Ordinal);
        bool changed = false;
        var here = new Dictionary<string, ClipEntry>(StringComparer.Ordinal);
        foreach (var entry in _history.Entries)
            if (entry.Shared is { } name)
                here[name] = entry;

        // What was deleted here
        foreach (var (name, time) in _state.Gone.ToArray())
        {
            if (!here.ContainsKey(name)) // or it was brought back
            {
                Write(Path.Combine(folder, name + GoneEnd), vault.Protect(BitConverter.GetBytes(time.Ticks), name + GoneEnd));
                File.Delete(Path.Combine(folder, name + CopyEnd));
                files.Remove(name + CopyEnd);
            }

            _state.Gone.Remove(name);
            changed = true;
        }

        // What was deleted elsewhere
        foreach (var file in files.Values.Where(file => file.Extension == GoneEnd).ToArray())
        {
            string name = Path.GetFileNameWithoutExtension(file.Name);
            here.TryGetValue(name, out var entry);
            files.TryGetValue(name + CopyEnd, out var copy);
            if (entry is null && copy is null)
            {
                if (DateTime.UtcNow - file.LastWriteTimeUtc > NewsStay)
                    TryDelete(file);
                continue;
            }

            if (ReadGone(vault, file, name) is not { } when)
                continue;
            // Copied again since then, here or somewhere else.
            if (entry is not null && entry.Modified > when)
            {
                TryDelete(file);
                if (_state.Files.TryGetValue(name, out var known))
                    known.Modified = default;
                changed = true;
                continue;
            }

            if (copy is not null && Read(vault, copy, name) is { } read && read.About.Modified > when)
            {
                TryDelete(file);
                continue;
            }

            if (entry is not null)
            {
                _history.RemoveShared(name);
                here.Remove(name);
            }

            if (copy is not null && TryDelete(copy))
                files.Remove(copy.Name);
            _state.Files.Remove(name);
            changed = true;
        }

        // What is new elsewhere
        int unreadable = 0;
        foreach (var file in files.Values.Where(file => file.Extension == CopyEnd))
        {
            string name = Path.GetFileNameWithoutExtension(file.Name);
            var known = _state.Files.GetValueOrDefault(name);
            if (known is not null && known.Stamp == StampOf(file) && known.Size == file.Length)
                continue;
            var read = Read(vault, file, name);
            if (read is null)
            {
                unreadable++; // often only half of it is there, and the next time it is whole
                continue;
            }

            var (about, content) = read.Value;
            here.TryGetValue(name, out var entry);
            // One that was here and is not any more got too old. It only comes back when someone did something with it.
            bool isWanted = entry is not null ? about.Modified > entry.Modified : known is null || about.Modified > known.Modified;
            if (isWanted && !_settings.Current.LeftOutApps.Contains(about.App ?? "", StringComparer.OrdinalIgnoreCase))
                _history.Take(content, name, news => Say(about, news));
            _state.Files[name] = new Known { Stamp = StampOf(file), Size = file.Length, Modified = about.Modified, IsMine = known?.IsMine == true };
            changed = true;
        }

        // What is new here
        int place = 0;
        foreach (var entry in _history.Entries)
        {
            bool isKept = History.IsKept(entry);
            bool isNew = !isKept && place++ < Newest && DateTime.UtcNow - entry.Copied < CopiesStay;
            if (entry.IsSensitive || entry.Size > Largest || !(isKept || entry.Shared is not null || isNew && _settings.Current.SyncWhat == SyncWhat.Everything))
                continue;
            string? name = entry.Shared;
            if (name is null)
            {
                name = _history.NameFor(vault, entry.Id);
                if (name is null)
                    continue;
                _history.SetShared(entry.Id, name);
            }

            var known = _state.Files.GetValueOrDefault(name);
            if (known is not null && known.Modified >= entry.Modified && (files.ContainsKey(name + CopyEnd) || !isKept))
                continue;
            if (_history.Load(entry.Id) is not { } content)
                continue;
            string path = Path.Combine(folder, name + CopyEnd);
            Write(path, Pack(vault, entry, content, name));
            var written = new FileInfo(path);
            _state.Files[name] = new Known { Stamp = StampOf(written), Size = written.Length, Modified = entry.Modified, IsMine = true };
            here[name] = entry;
            changed = true;
        }

        // Each computer clears up behind itself.
        foreach (var file in files.Values.Where(file => file.Extension == CopyEnd && DateTime.UtcNow - file.LastWriteTimeUtc > CopiesStay).ToArray())
        {
            string name = Path.GetFileNameWithoutExtension(file.Name);
            if (_state.Files.GetValueOrDefault(name) is { IsMine: true } && !(here.TryGetValue(name, out var entry) && History.IsKept(entry)) && TryDelete(file))
                changed = true;
        }

        foreach (var name in _state.Files.Keys.Where(name => !files.ContainsKey(name + CopyEnd) && !here.ContainsKey(name)).ToArray())
            changed |= _state.Files.Remove(name);
        if (changed)
            Remember();
        Problem = unreadable > 0 && unreadable == files.Count ? "Nothing in the shared folder can be read yet. OddClipboard tries again." : null;
        Done = DateTime.UtcNow;
    }

    private void Watch(string folder)
    {
        if (_watcher is not null)
            return;
        try
        {
            _watcher = new FileSystemWatcher(folder) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size };
            _watcher.Created += (_, _) => Soon();
            _watcher.Changed += (_, _) => Soon();
            _watcher.Renamed += (_, _) => Soon();
            _watcher.Error += (_, _) => Soon();
            _watcher.EnableRaisingEvents = true;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or PlatformNotSupportedException)
        {
            _watcher?.Dispose(); // some network drives tell nothing, and then it is looked at now and then
            _watcher = null;
        }
    }

    // Files

    internal static byte[] Pack(Vault vault, ClipEntry entry, ClipContent content, string name)
    {
        var about = JsonSerializer.SerializeToUtf8Bytes(new About
        {
            Title = entry.Title, Group = entry.Group, App = entry.SourceApp, Words = entry.PictureText, Page = entry.PageTitle, Pinned = entry.IsPinned, Snippet = entry.IsSnippet,
            Modifiers = entry.KeyModifiers, Key = entry.Key, Copied = entry.Copied, Added = entry.Added, Modified = entry.Modified,
            Names = [.. content.Formats.Select(format => format.Name)], Sizes = [.. content.Formats.Select(format => format.Data.Length)]
        }, Json.Default.About);
        var all = new byte[4 + about.Length + content.Size];
        BinaryPrimitives.WriteInt32LittleEndian(all, about.Length);
        about.CopyTo(all, 4);
        int at = 4 + about.Length;
        foreach (var format in content.Formats)
        {
            format.Data.CopyTo(all, at);
            at += format.Data.Length;
        }

        return vault.Protect(all, name);
    }

    private static (About About, ClipContent Content)? Read(Vault vault, FileInfo file, string name)
    {
        try
        {
            return file.Length > Largest * 2 ? null : Unpack(vault, File.ReadAllBytes(file.FullName), name);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    internal static (About About, ClipContent Content)? Unpack(Vault vault, ReadOnlySpan<byte> packed, string name)
    {
        try
        {
            var all = vault.Open(packed, name);
            int length = BinaryPrimitives.ReadInt32LittleEndian(all);
            if (JsonSerializer.Deserialize(all.AsSpan(4, length), Json.Default.About) is not { } about || about.Names.Length != about.Sizes.Length)
                return null;
            int at = 4 + length;
            var formats = new List<ClipFormat>();
            for (int i = 0; i < about.Names.Length; i++)
            {
                formats.Add(new ClipFormat(about.Names[i], all.AsSpan(at, about.Sizes[i]).ToArray()));
                at += about.Sizes[i];
            }

            return (about, new ClipContent(formats));
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>What another computer or a backup says about a copy.</summary>
    internal static void Say(About about, ClipEntry news)
    {
        (news.Title, news.Group, news.SourceApp, news.PictureText, news.PageTitle) = (about.Title, about.Group, about.App, about.Words, about.Page);
        (news.IsPinned, news.IsSnippet, news.KeyModifiers, news.Key) = (about.Pinned, about.Snippet, about.Modifiers, about.Key);
        (news.Copied, news.Added, news.Modified) = (about.Copied, about.Added, about.Modified);
    }

    private static DateTime? ReadGone(Vault vault, FileInfo file, string name)
    {
        try
        {
            return new DateTime(BitConverter.ToInt64(vault.Open(File.ReadAllBytes(file.FullName), name + GoneEnd)), DateTimeKind.Utc);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Under another name first, so that nobody ever sees half of it.</summary>
    private static void Write(string path, byte[] data)
    {
        string temporary = path + "." + Environment.ProcessId + ".new";
        File.WriteAllBytes(temporary, data);
        File.Move(temporary, path, overwrite: true);
    }

    private static bool TryDelete(FileInfo file)
    {
        try
        {
            file.Delete();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public void Dispose()
    {
        _history.Unshared -= Forgotten;
        _history.Changed -= Soon;
        _settings.Changed -= SettingsChanged;
        _timer.Dispose();
        lock (_work)
        {
            if (_isDisposed)
                return;
            try
            {
                // What was copied last is there when the next computer starts.
                if (_state.Gone.Count > 0 || _history.Entries.Any(entry => entry.Shared is { } name && _state.Files.GetValueOrDefault(name)?.Modified < entry.Modified))
                    Look();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The next time.
            }

            _isDisposed = true;
            _watcher?.Dispose();
            _vault?.Dispose();
        }
    }
}
