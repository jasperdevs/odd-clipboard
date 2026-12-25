using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;

namespace OddClipboard;

/// <summary>How much is kept. Pinned copies, snippets and what is in a group never count and never go by themselves. 0 is no limit.</summary>
public sealed record HistoryLimits(int Items = 1000, int Days = 90, long Bytes = 512L * 1024 * 1024);

/// <summary>What happened when the history was opened.</summary>
public enum HistoryStart
{
    Fine,

    /// <summary>The old one could not be read. It was put aside, not deleted, and this is a new one.</summary>
    StartedOver,

    /// <summary>The system did not give the key, or the folder can't be written. Nothing is saved this time.</summary>
    OnlyInMemory
}

/// <summary>
/// Everything that was copied, newest first. What the list and search need is in memory; the copies themselves are in a
/// database file, each part encrypted. All methods can be called from any thread.
/// </summary>
public sealed partial class History : IDisposable
{
    /// <summary>So many letters of a copy are in the list. All of it is kept, and search reads the rest when it is needed.</summary>
    public const int SearchableLength = 8192;

    private const string Place = "clip", FormatPlace = "format", ThumbnailPlace = "thumbnail";

    private readonly object _gate = new();
    private readonly SqliteConnection? _file;
    private readonly Vault _vault;
    private readonly Dictionary<long, Row> _rows = [];
    private readonly Dictionary<long, ClipContent> _memory = [];
    private readonly Dictionary<string, long> _byHash = new(StringComparer.Ordinal);
    private ClipEntry[]? _sorted;
    private long _nextMemoryId = -1, _lastTime;
    private bool _disposed;

    private sealed record Row(ClipEntry Entry, string Hash);

    /// <summary>What is written for each copy, encrypted.</summary>
    internal sealed class Saved
    {
        public ClipKind Kind { get; set; }
        public string Text { get; set; } = "";
        public string? Title { get; set; }
        public string? Group { get; set; }
        public string? App { get; set; }
        public string? PictureText { get; set; }
        public bool Pinned { get; set; }
        public bool Snippet { get; set; }
        public DateTime Copied { get; set; }
        public DateTime Added { get; set; }
        public DateTime? Pasted { get; set; }
        public int Times { get; set; }
        public long Size { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public string[] Formats { get; set; } = [];
        public string Hash { get; set; } = "";
        public string? Page { get; set; }
        public uint Modifiers { get; set; }
        public uint Key { get; set; }
        public int Rank { get; set; }
        public string? Shared { get; set; }
        public DateTime Modified { get; set; }
    }

    [JsonSerializable(typeof(Saved))]
    [JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault)]
    private sealed partial class SavedJson : JsonSerializerContext;

    private History(SqliteConnection? file, Vault vault)
    {
        _file = file;
        _vault = vault;
    }

    public HistoryStart Start { get; private set; }
    public KeyPlace KeyPlace { get; private set; }

    /// <summary>It is only in memory because the system did not give the key, and not because of the folder.</summary>
    public bool HasNoKey { get; private set; }

    /// <summary>Something was added, changed or removed. Raised on the thread that did it.</summary>
    public event Action? Changed;

    /// <summary>A copy could not be saved, for example because the disk is full. It is still there until the app closes.</summary>
    public event Action<Exception>? SaveFailed;

    /// <summary>The user deleted these from the folder that several computers share. Not raised for what just got too old.</summary>
    internal event Action<IReadOnlyList<string>>? Unshared;

    /// <summary>Something could not be deleted from the disk. It is still in the list, too.</summary>
    public event Action<Exception>? DeleteFailed;

    // Opening

    public static History InMemory() => new(null, new Vault(RandomNumberGenerator.GetBytes(32)));

    /// <summary>Opens the history in this folder, or makes one. Never deletes one that it can't read.</summary>
    public static History Open(string folder, IKeyStore keys)
    {
        string path = Path.Combine(folder, "history.db");
        byte[]? key;
        try
        {
            Directory.CreateDirectory(folder);
            key = keys.Load();
        }
        catch (Exception ex) when (ex is KeyUnavailableException or IOException or UnauthorizedAccessException)
        {
            return Temporary(noKey: ex is KeyUnavailableException);
        }

        bool startedOver = false;
        if (key is null)
        {
            // Without the key an old history can never be read again, but it might come back with the key.
            startedOver = File.Exists(path);
            if (startedOver && !PutAside(path))
                return Temporary();
            key = RandomNumberGenerator.GetBytes(32);
            try
            {
                keys.PutAside();
                keys.Save(key);
            }
            catch (Exception ex) when (ex is KeyUnavailableException or IOException or UnauthorizedAccessException or CryptographicException)
            {
                return Temporary(noKey: ex is not (IOException or UnauthorizedAccessException));
            }
        }

        for (int attempt = 0; attempt < 2; attempt++)
        {
            SqliteConnection? file = null;
            try
            {
                file = Connect(path);
                var history = new History(file, new Vault(key)) { KeyPlace = keys.Place };
                if (history.TryLoad())
                {
                    history.Start = startedOver ? HistoryStart.StartedOver : HistoryStart.Fine;
                    return history;
                }
            }
            catch (SqliteException ex) when (ex.SqliteErrorCode is 26 or 11) // not a database, damaged
            {
            }
            catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
            {
                file?.Dispose();
                return Temporary();
            }

            file?.Dispose();
            if (!PutAside(path))
                return Temporary();
            startedOver = true;
        }

        return Temporary();

        static History Temporary(bool noKey = false)
        {
            var history = InMemory();
            history.Start = HistoryStart.OnlyInMemory;
            history.HasNoKey = noKey;
            return history;
        }
    }

    /// <summary>Only looks at a history, also while the app runs. Null when there is none, or no key for it. Changes nothing.</summary>
    public static History? OpenToRead(string folder, IKeyStore keys)
    {
        string path = Path.Combine(folder, "history.db");
        if (!File.Exists(path))
            return null;
        try
        {
            if (keys.Load() is not { } key)
                return null;
            var file = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false, DefaultTimeout = Patience, Mode = SqliteOpenMode.ReadOnly }.ToString());
            file.Open();
            var history = new History(file, new Vault(key)) { KeyPlace = keys.Place };
            if (history.TryLoad())
                return history;
            history.Dispose();
        }
        catch (Exception ex) when (ex is SqliteException or KeyUnavailableException or IOException or UnauthorizedAccessException)
        {
        }

        return null;
    }

    private static bool PutAside(string path)
    {
        try
        {
            string aside = Path.Combine(Path.GetDirectoryName(path)!, $"history-unreadable-{DateTime.Now:yyyyMMdd-HHmmss}");
            foreach (var ending in (string[])["", "-wal", "-shm"])
                if (File.Exists(path + ending))
                    File.Move(path + ending, aside + ".db" + ending);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>In seconds, while another program holds the file, such as one for backups. Usually it would be 30, and the window would stand still.</summary>
    private const int Patience = 3;

    private static SqliteConnection Connect(string path)
    {
        if (!OperatingSystem.IsWindows() && !File.Exists(path))
            using (new FileStream(path, new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite })) { }
        var file = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false, DefaultTimeout = Patience }.ToString());
        try
        {
            file.Open();
            using var command = file.CreateCommand();
            // What is deleted is overwritten, so that it can't be found in the file later.
            command.CommandText = """
                PRAGMA busy_timeout = 3000;
                PRAGMA auto_vacuum = INCREMENTAL;
                PRAGMA journal_mode = WAL;
                PRAGMA synchronous = NORMAL;
                PRAGMA secure_delete = ON;
                PRAGMA foreign_keys = ON;
                PRAGMA cache_size = -1024;
                PRAGMA journal_size_limit = 1048576;
                CREATE TABLE IF NOT EXISTS info (name TEXT PRIMARY KEY, value BLOB NOT NULL);
                CREATE TABLE IF NOT EXISTS clips (id INTEGER PRIMARY KEY AUTOINCREMENT, about BLOB NOT NULL, thumbnail BLOB);
                CREATE TABLE IF NOT EXISTS formats (clip INTEGER NOT NULL REFERENCES clips(id) ON DELETE CASCADE, place INTEGER NOT NULL, name BLOB NOT NULL, data BLOB NOT NULL, PRIMARY KEY (clip, place));
                """;
            command.ExecuteNonQuery();
            return file;
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }

    /// <summary>False when it was written with another key.</summary>
    private bool TryLoad()
    {
        using (var check = Command("SELECT value FROM info WHERE name = 'key'"))
        {
            if (check.ExecuteScalar() is byte[] mark)
            {
                try
                {
                    _vault.Open(mark, "key");
                }
                catch (CryptographicException)
                {
                    return false;
                }
            }
            else
            {
                using var write = Command("INSERT INTO info (name, value) VALUES ('key', $value)", ("$value", _vault.Protect("OddClipboard"u8, "key")));
                write.ExecuteNonQuery();
            }
        }

        using var command = Command("SELECT id, about FROM clips");
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            long id = reader.GetInt64(0);
            Saved? saved;
            try
            {
                saved = JsonSerializer.Deserialize(_vault.Open(reader.GetFieldValue<byte[]>(1), Place + id), SavedJson.Default.Saved);
            }
            catch (Exception ex) when (ex is CryptographicException or JsonException)
            {
                // One damaged row must not cost the others.
                continue;
            }

            if (saved is null)
                continue;
            var entry = new ClipEntry
            {
                Id = id, Kind = saved.Kind, Text = saved.Text, Title = saved.Title, Group = saved.Group, SourceApp = saved.App, PictureText = saved.PictureText,
                IsPinned = saved.Pinned, IsSnippet = saved.Snippet, Copied = saved.Copied, Added = saved.Added, LastPasted = saved.Pasted, TimesPasted = saved.Times,
                Size = saved.Size, Width = saved.Width, Height = saved.Height, Formats = saved.Formats, PageTitle = saved.Page, KeyModifiers = saved.Modifiers, Key = saved.Key,
                Rank = saved.Rank, Shared = saved.Shared, Modified = saved.Modified
            };
            _rows[id] = new Row(entry, saved.Hash);
            if (!saved.Snippet)
                _byHash[saved.Hash] = id;
            _lastTime = Math.Max(_lastTime, saved.Copied.Ticks);
        }

        if (_lastTime > 0)
            _clock = new DateTime(_lastTime, DateTimeKind.Utc);
        return true;
    }

    private SqliteCommand Command(string text, params ReadOnlySpan<(string Name, object? Value)> values)
    {
        var command = _file!.CreateCommand();
        command.CommandText = text;
        foreach (var (name, value) in values)
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return command;
    }

    // Reading

    /// <summary>All copies and snippets, the newest first. The list does not change; ask again after <see cref="Changed"/>.</summary>
    public IReadOnlyList<ClipEntry> Entries
    {
        get
        {
            lock (_gate)
                return _sorted ??= [.. _rows.Values.Select(row => row.Entry).OrderByDescending(entry => entry.Copied).ThenByDescending(entry => entry.Id)];
        }
    }

    public IEnumerable<ClipEntry> Copies => Entries.Where(entry => !entry.IsSnippet);
    public ClipEntry? Newest => Copies.FirstOrDefault();

    public ClipEntry? Find(long id)
    {
        lock (_gate)
            return _rows.GetValueOrDefault(id)?.Entry;
    }

    public IReadOnlyList<string> Groups => [.. Entries.Select(entry => entry.Group).OfType<string>().Distinct(StringComparer.CurrentCultureIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase)];

    /// <summary>All the words of a copy, also when only the start of them is in the list.</summary>
    public string WholeText(ClipEntry entry) => entry.IsCut && Load(entry.Id) is { } content ? WordsOf(content, entry.Kind) : entry.Text;

    /// <summary>Everything of it, for pasting. Null when it is gone or can't be read.</summary>
    public ClipContent? Load(long id)
    {
        lock (_gate)
        {
            if (_memory.TryGetValue(id, out var content))
                return content;
            if (_file is null || _disposed || !_rows.ContainsKey(id))
                return null;
            try
            {
                var formats = new List<ClipFormat>();
                using var command = Command("SELECT place, name, data FROM formats WHERE clip = $id ORDER BY place", ("$id", id));
                using var reader = command.ExecuteReader();
                while (reader.Read())
                {
                    string place = $"{FormatPlace}{id}.{reader.GetInt64(0)}";
                    formats.Add(new ClipFormat(Encoding.UTF8.GetString(_vault.Open(reader.GetFieldValue<byte[]>(1), place + ".name")), _vault.Open(reader.GetFieldValue<byte[]>(2), place)));
                }

                return formats.Count > 0 ? new ClipContent(formats) : null;
            }
            catch (Exception ex) when (ex is SqliteException or CryptographicException)
            {
                return null;
            }
        }
    }

    /// <summary>A small PNG of a picture, made on the way in.</summary>
    public byte[]? LoadThumbnail(long id)
    {
        lock (_gate)
        {
            if (_file is null || _disposed || id < 0)
                return _thumbnails.GetValueOrDefault(id);
            try
            {
                using var command = Command("SELECT thumbnail FROM clips WHERE id = $id", ("$id", id));
                return command.ExecuteScalar() is byte[] data ? _vault.Open(data, ThumbnailPlace + id) : null;
            }
            catch (Exception ex) when (ex is SqliteException or CryptographicException)
            {
                return null;
            }
        }
    }

    private readonly Dictionary<long, byte[]> _thumbnails = [];

    // Writing

    /// <summary>The time now, but never the same twice, so that the order of two quick copies is certain.</summary>
    private DateTime Now()
    {
        _lastTime = Math.Max(_lastTime + 1, DateTime.UtcNow.Ticks);
        return new DateTime(_lastTime, DateTimeKind.Utc);
    }

    /// <summary>Adds a copy, or moves it up when it is there already.</summary>
    /// <param name="onlyInMemory">It looks like a secret: it never gets to the disk.</param>
    public ClipEntry? Add(ClipContent content, string? sourceApp = null, bool onlyInMemory = false)
    {
        if (content.IsEmpty)
            return null;
        ClipEntry entry;
        byte[]? thumbnail = null;
        int width = 0, height = 0;
        var kind = TextRules.KindOf(content);
        // Done before the lock: a large picture takes a moment, and the list must not wait for it.
        if (content.Get(ClipFormats.Png) is { } png && PictureFiles.TryReadSize(png, out width, out height) && kind == ClipKind.Image)
            thumbnail = content.Small ?? MakeThumbnail(png, width, height);
        string hash = _vault.HashOf(Identity(content, kind));
        lock (_gate)
        {
            if (_disposed)
                return null;
            if (_byHash.TryGetValue(hash, out long same) && _rows.TryGetValue(same, out var row))
            {
                entry = row.Entry;
                entry.Added = entry.Copied = entry.Modified = Now();
                entry.PageTitle = PageTitleOf(content, kind) ?? entry.PageTitle;
                entry.Ticks = Environment.TickCount64;
                entry.SourceApp = sourceApp ?? entry.SourceApp;
                // The same words from another program can come with other formatting. The last one counts.
                if (!SameFormats(content, entry) && Load(same) is { } old && !Same(old, content))
                {
                    entry.Formats = [.. content.Formats.Select(format => format.Name)];
                    entry.Size = content.Size;
                    Save(row with { Entry = entry }, content, null, replace: true);
                }
                else
                    SaveAbout(row);
            }
            else
            {
                entry = new ClipEntry
                {
                    Kind = kind,
                    Text = Searchable(content, kind),
                    SourceApp = sourceApp,
                    IsSensitive = onlyInMemory,
                    Copied = Now(),
                    Size = content.Size,
                    Width = width,
                    Height = height,
                    Formats = [.. content.Formats.Select(format => format.Name)]
                };
                entry.PageTitle = PageTitleOf(content, kind);
                entry.Added = entry.Modified = entry.Copied;
                Save(new Row(entry, hash), content, thumbnail, replace: false);
            }

            _sorted = null;
        }

        Changed?.Invoke();
        return entry;
    }

    /// <summary>A text that is kept for pasting often. It has a name and does not come from the clipboard.</summary>
    public ClipEntry AddSnippet(string title, string text, string? group = null, (uint Modifiers, uint Key) keys = default)
    {
        var content = ClipContent.FromText(text);
        var entry = new ClipEntry
        {
            Kind = TextRules.KindOf(content), Text = Searchable(content, ClipKind.Text), Title = title.Trim().Length > 0 ? title.Trim() : null, Group = Clean(group), IsSnippet = true,
            Size = content.Size, Formats = [ClipFormats.Text], KeyModifiers = keys.Modifiers, Key = keys.Key
        };
        lock (_gate)
        {
            entry.Added = entry.Copied = entry.Modified = Now();
            Save(new Row(entry, _vault.HashOf(Identity(content, entry.Kind))), content, null, replace: false);
            _sorted = null;
        }

        Changed?.Invoke();
        return entry;
    }

    private static string? Clean(string? name) => string.IsNullOrWhiteSpace(name) ? null : name.Trim();

    public void SetPinned(long id, bool pinned)
    {
        if (pinned)
            id = Keep(id);
        Update(id, entry =>
        {
            entry.IsPinned = pinned;
            entry.Rank = 0;
            if (!pinned)
                entry.Group = null;
        });
    }

    /// <summary>
    /// Someone who pins what looks like a secret wants it to stay, so from then on it is a copy like any other.
    /// Returns its new number.
    /// </summary>
    private long Keep(long id)
    {
        lock (_gate)
        {
            if (_rows.GetValueOrDefault(id) is not { Entry.IsSensitive: true } row || Load(id) is not { } content)
                return id;
            var thumbnail = LoadThumbnail(id);
            Remove([id]);
            row.Entry.IsSensitive = false;
            Save(row, content, thumbnail, replace: false);
            _sorted = null;
            return row.Entry.Id;
        }
    }

    /// <summary>The pinned ones in the order of the user, and new ones before those that were moved.</summary>
    public static IOrderedEnumerable<ClipEntry> InOrder(IEnumerable<ClipEntry> pinned) => pinned.OrderBy(entry => entry.Rank).ThenByDescending(entry => entry.Copied);

    /// <summary>Moves a pinned copy up or down among the others, or to the top with a large number.</summary>
    public void MovePinned(long id, int by)
    {
        lock (_gate)
        {
            var order = InOrder(Entries.Where(entry => entry is { IsPinned: true, IsSnippet: false })).ToList();
            int at = order.FindIndex(entry => entry.Id == id), to = Math.Clamp(at + by, 0, Math.Max(0, order.Count - 1));
            if (at < 0 || at == to)
                return;
            var moved = order[at];
            order.RemoveAt(at);
            order.Insert(to, moved);
            for (int i = 0; i < order.Count; i++)
                if (order[i].Rank != i + 1 && _rows.GetValueOrDefault(order[i].Id) is { } row)
                {
                    row.Entry.Rank = i + 1;
                    SaveAbout(row);
                }
        }

        Changed?.Invoke();
    }

    /// <summary>What is in a group is there to stay, so it is pinned too.</summary>
    public void SetGroup(long id, string? group)
    {
        if (Clean(group) is not null)
            id = Keep(id);
        Update(id, entry =>
        {
            entry.Group = Clean(group);
            entry.IsPinned |= entry.Group is not null && !entry.IsSnippet;
        });
    }

    public void SetTitle(long id, string? title) => Update(id, entry => entry.Title = Clean(title));
    public void SetPictureText(long id, string text) => Update(id, entry => entry.PictureText = text.Length > SearchableLength ? text[..SearchableLength] : text, tellOthers: false);

    /// <summary>The other snippet that has this shortcut already.</summary>
    public ClipEntry? SnippetWith(uint modifiers, uint key, long except) => key == 0 ? null : Entries.FirstOrDefault(entry => entry.IsSnippet && entry.Id != except && (entry.KeyModifiers, entry.Key) == (modifiers, key));

    /// <summary>The shortcut that pastes this snippet. Another snippet that had it loses it.</summary>
    public void SetKeys(long id, uint modifiers, uint key)
    {
        if (key != 0)
            foreach (var other in Entries.Where(entry => entry.Id != id && entry.Key == key && entry.KeyModifiers == modifiers))
                Update(other.Id, entry => (entry.KeyModifiers, entry.Key) = (0, 0));
        Update(id, entry => (entry.KeyModifiers, entry.Key) = (modifiers, key));
    }

    /// <summary>It was pasted. With <paramref name="moveUp"/> it is the newest again, as if it was copied.</summary>
    public void MarkPasted(long id, bool moveUp) => Update(id, entry =>
    {
        entry.LastPasted = DateTime.UtcNow;
        entry.TimesPasted++;
        if (moveUp && !entry.IsSnippet)
            entry.Copied = Now();
    }, tellOthers: false);

    /// <summary>
    /// Other text for the same entry. Its formatting goes, because it belonged to the old text. False when the entry is gone:
    /// it can get too old while someone is still writing.
    /// </summary>
    public bool Edit(long id, string text) => Change(id, ClipContent.FromText(text), null);

    /// <summary>A copy as it was before it was edited.</summary>
    public sealed record Former(long Id, ClipContent Content, string? PageTitle);

    public Former? Remember(long id) => Find(id) is { } entry && Load(id) is { } content ? new Former(id, content, entry.PageTitle) : null;

    /// <summary>Brings the text back that was there before an edit. False when the copy is gone.</summary>
    public bool PutBack(Former former) => Change(former.Id, former.Content, former.PageTitle);

    private bool Change(long id, ClipContent content, string? pageTitle)
    {
        IReadOnlyList<string> unshared = [];
        lock (_gate)
        {
            if (_rows.GetValueOrDefault(id) is not { } row)
                return false;
            var entry = row.Entry;
            entry.Kind = TextRules.KindOf(content);
            entry.Text = Searchable(content, entry.Kind);
            entry.Size = content.Size;
            entry.Formats = [.. content.Formats.Select(format => format.Name)];
            entry.PageTitle = pageTitle;
            entry.Modified = Now();
            // To the other computers this is another copy, except for a snippet, which stays the same one.
            if (!entry.IsSnippet && entry.Shared is { } old)
                (unshared, entry.Shared) = ([old], null);
            entry.Changed();
            Forget(row);
            Save(new Row(entry, _vault.HashOf(Identity(content, entry.Kind))), content, null, replace: true);
            Shrink();
            _sorted = null;
        }

        Tell(unshared);
        Changed?.Invoke();
        return true;
    }

    private void Update(long id, Action<ClipEntry> change, bool tellOthers = true)
    {
        lock (_gate)
        {
            if (_rows.GetValueOrDefault(id) is not { } row)
                return;
            change(row.Entry);
            if (tellOthers)
                row.Entry.Modified = Now();
            row.Entry.Changed();
            SaveAbout(row);
            _sorted = null;
        }

        Changed?.Invoke();
    }

    private void Forget(Row row)
    {
        if (_byHash.TryGetValue(row.Hash, out long id) && id == row.Entry.Id)
            _byHash.Remove(row.Hash);
    }

    private void Save(Row row, ClipContent content, byte[]? thumbnail, bool replace)
    {
        var entry = row.Entry;
        if (_file is null || entry.IsSensitive || (replace && entry.Id < 0))
            KeepInMemory();
        else
        {
            try
            {
                using var transaction = _file.BeginTransaction();
                if (!replace)
                {
                    using var insert = Command("INSERT INTO clips (about) VALUES (x''); SELECT last_insert_rowid();");
                    entry.Id = (long)insert.ExecuteScalar()!;
                }
                else
                    using (var delete = Command("DELETE FROM formats WHERE clip = $id", ("$id", entry.Id)))
                        delete.ExecuteNonQuery();
                using (var about = Command("UPDATE clips SET about = $about, thumbnail = coalesce($thumbnail, thumbnail) WHERE id = $id", ("$about", Pack(row)), ("$thumbnail", thumbnail is null ? null : _vault.Protect(thumbnail, ThumbnailPlace + entry.Id)), ("$id", entry.Id)))
                    about.ExecuteNonQuery();
                for (int i = 0; i < content.Formats.Count; i++)
                {
                    string place = $"{FormatPlace}{entry.Id}.{i}";
                    using var format = Command("INSERT INTO formats (clip, place, name, data) VALUES ($id, $place, $name, $data)", ("$id", entry.Id), ("$place", i),
                        ("$name", _vault.Protect(Encoding.UTF8.GetBytes(content.Formats[i].Name), place + ".name")), ("$data", _vault.Protect(content.Formats[i].Data, place)));
                    format.ExecuteNonQuery();
                }

                transaction.Commit();
                _memory.Remove(entry.Id);
            }
            catch (SqliteException ex)
            {
                if (!replace)
                    KeepInMemory();
                else
                    _memory[entry.Id] = content;
                SaveFailed?.Invoke(ex);
            }
        }

        _rows[entry.Id] = row;
        if (!entry.IsSnippet)
            _byHash[row.Hash] = entry.Id;

        void KeepInMemory()
        {
            if (entry.Id >= 0)
                entry.Id = _nextMemoryId--;
            _memory[entry.Id] = content;
            if (thumbnail is not null)
                _thumbnails[entry.Id] = thumbnail;
        }
    }

    private byte[] Pack(Row row)
    {
        var entry = row.Entry;
        return _vault.Protect(JsonSerializer.SerializeToUtf8Bytes(new Saved
        {
            Kind = entry.Kind, Text = entry.Text, Title = entry.Title, Group = entry.Group, App = entry.SourceApp, PictureText = entry.PictureText,
            Pinned = entry.IsPinned, Snippet = entry.IsSnippet, Copied = entry.Copied, Added = entry.Added, Pasted = entry.LastPasted, Times = entry.TimesPasted,
            Size = entry.Size, Width = entry.Width, Height = entry.Height, Formats = [.. entry.Formats], Hash = row.Hash, Page = entry.PageTitle, Modifiers = entry.KeyModifiers, Key = entry.Key,
            Rank = entry.Rank, Shared = entry.Shared, Modified = entry.Modified
        }, SavedJson.Default.Saved), Place + entry.Id);
    }

    private void SaveAbout(Row row)
    {
        if (_file is null || _disposed || row.Entry.Id < 0)
            return;
        try
        {
            using var command = Command("UPDATE clips SET about = $about WHERE id = $id", ("$about", Pack(row)), ("$id", row.Entry.Id));
            command.ExecuteNonQuery();
        }
        catch (SqliteException ex)
        {
            SaveFailed?.Invoke(ex);
        }
    }

    // Removing

    /// <summary>What was deleted, for bringing it back while the window is still open.</summary>
    public sealed record Deleted(IReadOnlyList<(ClipEntry Entry, ClipContent Content, byte[]? Thumbnail)> Items);

    public Deleted Delete(params IReadOnlyList<long> ids)
    {
        var items = new List<(ClipEntry, ClipContent, byte[]?)>();
        lock (_gate)
        {
            foreach (long id in ids)
                if (_rows.GetValueOrDefault(id) is { } row && Load(id) is { } content)
                    items.Add((row.Entry, content, LoadThumbnail(id)));
            if (Remove(ids))
                Shrink();
            else
                items.Clear();
        }

        Tell(items.Select(item => item.Item1.Shared));
        Changed?.Invoke();
        return new Deleted(items);
    }

    public void Restore(Deleted deleted)
    {
        lock (_gate)
        {
            foreach (var (entry, content, thumbnail) in deleted.Items)
            {
                string hash = _vault.HashOf(Identity(content, entry.Kind));
                if (_rows.ContainsKey(entry.Id) || (!entry.IsSnippet && _byHash.ContainsKey(hash)))
                    continue;
                entry.Id = 0;
                entry.Modified = Now();
                Save(new Row(entry, hash), content, thumbnail, replace: false);
            }

            _sorted = null;
        }

        Changed?.Invoke();
    }

    /// <summary>Forgets what was copied last, whatever was pasted since then. False when there is nothing, or it did not work.</summary>
    public bool ForgetNewest()
    {
        bool done;
        string? shared;
        lock (_gate)
        {
            if (Copies.MaxBy(entry => entry.Added) is not { } last)
                return false;
            shared = last.Shared;
            done = Remove([last.Id]);
            Shrink();
        }

        if (done)
            Tell([shared]);

        Changed?.Invoke();
        return done;
    }

    private ClipEntry[] Since(DateTime? since, bool keepPinned) =>
        [.. _rows.Values.Select(row => row.Entry).Where(entry => !entry.IsSnippet && !(keepPinned && IsKept(entry)) && (since is null || entry.Added >= since))];

    /// <summary>So many would go with <see cref="Clear"/>.</summary>
    public int CountToClear(DateTime? since)
    {
        lock (_gate)
            return Since(since, keepPinned: true).Length;
    }

    /// <summary>Everything but the snippets, and with <paramref name="keepPinned"/> what was pinned stays too.</summary>
    /// <returns>False when the disk refused, and then all of it is still there.</returns>
    /// <param name="everywhere">Also on the computers that share a folder with this one.</param>
    /// <param name="since">Only what was copied after this, or everything.</param>
    public bool Clear(bool keepPinned = true, bool everywhere = true, DateTime? since = null)
    {
        bool done;
        ClipEntry[] gone;
        lock (_gate)
        {
            gone = Since(since, keepPinned);
            done = Remove([.. gone.Select(entry => entry.Id)]);
            Shrink();
        }

        if (done && everywhere)
            Tell(gone.Select(entry => entry.Shared));

        Changed?.Invoke();
        return done;
    }

    /// <summary>All copies from one program, for when it was only left out later.</summary>
    /// <returns>False when the disk refused, and then all of them are still there.</returns>
    public bool DeleteFrom(string app)
    {
        bool done;
        ClipEntry[] gone;
        lock (_gate)
        {
            gone = [.. _rows.Values.Select(row => row.Entry).Where(entry => !entry.IsSnippet && string.Equals(entry.SourceApp, app, StringComparison.OrdinalIgnoreCase))];
            done = Remove([.. gone.Select(entry => entry.Id)]);
        }

        if (done)
            Tell(gone.Select(entry => entry.Shared));
        Changed?.Invoke();
        return done;
    }

    private void Tell(IEnumerable<string?> names)
    {
        if (names.OfType<string>().ToArray() is { Length: > 0 } some)
            Unshared?.Invoke(some);
    }

    internal static bool IsKept(ClipEntry entry) => entry.IsPinned || entry.IsSnippet || entry.Group is not null;

    /// <summary>False when the disk refused. Then all of it stays in the list, because it would be there again after a restart.</summary>
    private bool Remove(IReadOnlyList<long> ids, bool quietly = false)
    {
        if (ids.Count == 0)
            return true;
        if (_file is not null && !_disposed && ids.Any(id => id >= 0))
        {
            try
            {
                using var transaction = _file.BeginTransaction();
                foreach (long id in ids.Where(id => id >= 0))
                    using (var command = Command("DELETE FROM clips WHERE id = $id", ("$id", id)))
                        command.ExecuteNonQuery();
                transaction.Commit();
            }
            catch (SqliteException ex)
            {
                if (!quietly)
                    DeleteFailed?.Invoke(ex);
                return false;
            }
        }

        foreach (long id in ids)
        {
            if (_rows.Remove(id, out var row))
            {
                Forget(row);
                Searcher.Forget(row.Entry);
            }

            _memory.Remove(id);
            _thumbnails.Remove(id);
        }

        _sorted = null;
        return true;
    }

    private DateTime _clock = DateTime.UtcNow;
    private long _believedFrom;

    /// <summary>
    /// A clock that jumps ahead is often just wrong, after the battery was empty for example, and must not cost anyone their
    /// history. Usually it is right again soon, so age only counts after an hour with the new time.
    /// </summary>
    internal bool Believes(DateTime now, long ticks)
    {
        if (now - _clock > TimeSpan.FromDays(1) && _rows.Count > 0)
            _believedFrom = ticks + (long)TimeSpan.FromHours(1).TotalMilliseconds;
        _clock = now;
        return ticks >= _believedFrom;
    }

    private int _held;

    /// <summary>As long as this is open, nothing goes for being too old or too much.</summary>
    internal IDisposable Hold()
    {
        Interlocked.Increment(ref _held);
        return new Held(this);
    }

    private sealed class Held(History history) : IDisposable
    {
        private bool _isOver;

        public void Dispose()
        {
            if (!_isOver)
                Interlocked.Decrement(ref history._held);
            _isOver = true;
        }
    }

    /// <summary>How many copies would go with these limits.</summary>
    public int CountOver(HistoryLimits limits) => Over(limits, DateTime.UtcNow, countsAge: true, []).Count;

    private List<long> Over(HistoryLimits limits, DateTime now, bool countsAge, List<long> without)
    {
        var gone = new List<long>();
        var others = without.ToHashSet();
        int items = 0;
        long bytes = 0;
        foreach (var entry in Entries)
        {
            if (IsKept(entry) || others.Contains(entry.Id))
                continue;
            // The newest always stays, however large it is, and does not push out the others.
            if (++items == 1)
                continue;
            bytes += entry.Size;
            if ((limits.Items > 0 && items > limits.Items) || (limits.Bytes > 0 && bytes > limits.Bytes) || (countsAge && limits.Days > 0 && now - entry.Copied > TimeSpan.FromDays(limits.Days)))
            {
                gone.Add(entry.Id);
                bytes -= entry.Size;
            }
        }

        return gone;
    }

    /// <summary>Removes what is over the limits, and secrets older than this. Returns how many went.</summary>
    public int Trim(HistoryLimits limits, TimeSpan secretsFor)
    {
        int count;
        lock (_gate)
        {
            var secrets = new List<long>();
            var now = DateTime.UtcNow;
            long ticks = Environment.TickCount64;
            bool believes = Believes(now, ticks);
            foreach (var entry in Entries)
                // By both clocks: one can be set, and the other may stand still while the computer sleeps.
                if (entry.IsSensitive && (now - entry.Copied > secretsFor || ticks - entry.Ticks > secretsFor.TotalMilliseconds))
                    secrets.Add(entry.Id);
            var gone = Volatile.Read(ref _held) > 0 ? [] : Over(limits, now, believes, secrets);

            // Tried again in a minute.
            count = (Remove(secrets, quietly: true) ? secrets.Count : 0) + (Remove(gone, quietly: true) ? gone.Count : 0);
            if (count > 0)
                Shrink();
        }

        if (count > 0)
            Changed?.Invoke();
        return count;
    }

    /// <summary>Gives the space of what was deleted back to the disk.</summary>
    private void Shrink()
    {
        if (_file is null || _disposed)
            return;
        try
        {
            using var command = Command("PRAGMA incremental_vacuum; PRAGMA wal_checkpoint(TRUNCATE);");
            command.ExecuteNonQuery();
        }
        catch (SqliteException)
        {
            // Next time.
        }
    }

    /// <summary>Lets go of what search worked out, while nobody is searching.</summary>
    public void Rest()
    {
        Searcher.Rest();
        lock (_gate)
            foreach (var row in _rows.Values)
                row.Entry.Changed();
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
                return;
            Shrink();
            _disposed = true;
            _file?.Dispose();
            _vault.Dispose();
            _memory.Clear();
        }
    }

    // What several computers share. FolderSync decides what comes in and goes out.

    /// <summary>Remembers under which name it is in the folder. The others need not hear of that.</summary>
    internal void SetShared(long id, string name)
    {
        lock (_gate)
            if (_rows.GetValueOrDefault(id) is { } row)
            {
                row.Entry.Shared = name;
                SaveAbout(row);
            }
    }

    /// <summary>What makes it the same copy on every computer, by a key they all have.</summary>
    internal string? NameFor(Vault shared, long id)
    {
        if (Find(id) is not { } entry || Load(id) is not { } content)
            return null;
        // Two snippets can have the same text, and one can get another text and stay the same snippet.
        return shared.HashOf(entry.IsSnippet ? Guid.NewGuid().ToByteArray() : Identity(content, entry.Kind))[..40];
    }

    /// <summary>A copy from another computer: a new one, or news about one that is here.</summary>
    internal ClipEntry? Take(ClipContent content, string name, Action<ClipEntry> about)
    {
        if (content.IsEmpty)
            return null;
        var kind = TextRules.KindOf(content);
        int width = 0, height = 0;
        byte[]? thumbnail = content.Get(ClipFormats.Png) is { } png && PictureFiles.TryReadSize(png, out width, out height) && kind == ClipKind.Image ? MakeThumbnail(png, width, height) : null;
        var news = new ClipEntry { Kind = kind, Text = Searchable(content, kind), Size = content.Size, Width = width, Height = height, Formats = [.. content.Formats.Select(format => format.Name)] };
        about(news);
        string hash = _vault.HashOf(Identity(content, kind));
        lock (_gate)
        {
            if (_disposed)
                return null;
            var row = _rows.Values.FirstOrDefault(one => name.Length > 0 && one.Entry.Shared == name) ?? (!news.IsSnippet && _byHash.TryGetValue(hash, out long same) ? _rows.GetValueOrDefault(same) : null);
            if (row is null || row.Entry.IsSensitive)
            {
                if (row is not null)
                    Remove([row.Entry.Id]);
                news.Shared = name.Length > 0 ? name : null;
                Save(new Row(news, hash), content, thumbnail, replace: false);
            }
            else
            {
                var entry = row.Entry;
                bool wasHere = name.Length > 0 && entry.Shared == name;
                if (name.Length > 0)
                    entry.Shared = name;
                // One that both had already keeps what either of them did with it.
                entry.IsPinned = news.IsPinned || !wasHere && entry.IsPinned;
                entry.Group = news.Group ?? (wasHere ? null : entry.Group);
                entry.Title = news.Title ?? (wasHere ? null : entry.Title);
                if (news.Key != 0 || wasHere)
                    (entry.KeyModifiers, entry.Key) = (news.KeyModifiers, news.Key);
                entry.Copied = news.Copied > entry.Copied ? news.Copied : entry.Copied;
                entry.Added = news.Added > entry.Added ? news.Added : entry.Added;
                entry.PageTitle ??= news.PageTitle;
                entry.Modified = news.Modified > entry.Modified ? news.Modified : entry.Modified;
                (entry.Kind, entry.Text, entry.Size, entry.Formats) = (news.Kind, news.Text, news.Size, news.Formats);
                entry.Changed();
                Forget(row);
                Save(new Row(entry, hash), content, thumbnail, replace: true);
                news = entry;
            }

            _sorted = null;
        }

        Changed?.Invoke();
        return news;
    }

    /// <summary>A copy from a backup. One that is here already only gets what the backup knows more about it.</summary>
    internal void Bring(ClipContent content, Action<ClipEntry> about)
    {
        var news = new ClipEntry();
        about(news);
        if (news.IsSnippet && Entries.Any(entry => entry.IsSnippet && entry.Title == news.Title && entry.Kind is not (ClipKind.Files or ClipKind.Image) && Load(entry.Id)?.Text == content.Text))
            return;
        Take(content, "", about);
    }

    /// <summary>Another computer deleted it.</summary>
    internal bool RemoveShared(string name)
    {
        bool done;
        lock (_gate)
        {
            long[] ids = [.. _rows.Values.Where(row => row.Entry.Shared == name).Select(row => row.Entry.Id)];
            done = ids.Length > 0 && Remove(ids);
            Shrink();
        }

        if (done)
            Changed?.Invoke();
        return done;
    }

    private readonly Dictionary<string, byte[]> _notes = [];

    /// <summary>Something else that belongs to the history and is as secret as it.</summary>
    internal byte[]? ReadNote(string name)
    {
        lock (_gate)
        {
            if (_file is null || _disposed)
                return _notes.GetValueOrDefault(name);
            try
            {
                using var command = Command("SELECT value FROM info WHERE name = $name", ("$name", "note." + name));
                return command.ExecuteScalar() is byte[] data ? _vault.Open(data, "note." + name) : null;
            }
            catch (Exception ex) when (ex is SqliteException or CryptographicException)
            {
                return null;
            }
        }
    }

    internal bool WriteNote(string name, byte[]? data)
    {
        lock (_gate)
        {
            if (_file is null || _disposed)
            {
                if (data is null)
                    _notes.Remove(name);
                else
                    _notes[name] = data;
                return true;
            }

            try
            {
                using var command = data is null ? Command("DELETE FROM info WHERE name = $name", ("$name", "note." + name))
                    : Command("INSERT INTO info (name, value) VALUES ($name, $value) ON CONFLICT (name) DO UPDATE SET value = $value", ("$name", "note." + name), ("$value", _vault.Protect(data, "note." + name)));
                command.ExecuteNonQuery();
                return true;
            }
            catch (SqliteException)
            {
                return false;
            }
        }
    }

    // What a copy is

    /// <summary>The words of a link, when the browser sent more than its address.</summary>
    private static string? PageTitleOf(ClipContent content, ClipKind kind)
    {
        if (kind != ClipKind.Link || content.Html is not { Length: < 200_000 } html || content.Text is not { } text)
            return null;
        string title = TextRules.OneLine(TextRules.TextOfHtml(html), 200);
        return title.Length > 0 && !TextRules.IsLink(title) && !title.Equals(text.Trim(), StringComparison.OrdinalIgnoreCase) && !text.Contains("://" + title.TrimEnd('…'), StringComparison.OrdinalIgnoreCase) ? title : null;
    }

    /// <summary>What makes two copies the same: the words, the picture or the files, whatever else came with them.</summary>
    private static byte[] Identity(ClipContent content, ClipKind kind)
    {
        var data = kind switch
        {
            ClipKind.Files => content.Get(ClipFormats.Files),
            ClipKind.Image => content.Get(ClipFormats.Png),
            _ => content.Get(ClipFormats.Text) ?? content.Get(ClipFormats.Html)
        } ?? content.Formats[0].Data;
        return [(byte)(kind == ClipKind.Files ? 1 : kind == ClipKind.Image ? 2 : 0), .. data];
    }

    private static string WordsOf(ClipContent content, ClipKind kind) => kind switch
    {
        ClipKind.Files => string.Join("\n", content.Files),
        ClipKind.Image => "",
        _ => content.Text ?? (content.Html is { } html ? TextRules.TextOfHtml(html) : "")
    };

    private static string Searchable(ClipContent content, ClipKind kind)
    {
        string text = WordsOf(content, kind);
        if (text.Length <= SearchableLength)
            return text;
        return char.IsHighSurrogate(text[SearchableLength - 1]) ? text[..(SearchableLength - 1)] : text[..SearchableLength];
    }

    private static bool SameFormats(ClipContent content, ClipEntry entry) =>
        entry.Size == content.Size && entry.Formats.Count == content.Formats.Count && content.Formats.All(format => entry.Formats.Contains(format.Name)) && !entry.IsFormatted;

    private static bool Same(ClipContent a, ClipContent b) =>
        a.Formats.Count == b.Formats.Count && a.Formats.Zip(b.Formats).All(pair => pair.First.Name == pair.Second.Name && pair.First.Data.AsSpan().SequenceEqual(pair.Second.Data));

    private static byte[]? MakeThumbnail(byte[] png, int width, int height)
    {
        // Small ones are their own thumbnail, and for huge ones it would take too much memory.
        if (png.Length <= 32 * 1024 && width <= 640 && height <= 640)
            return png;
        if ((long)width * height > 100_000_000)
            return null;
        return PictureFiles.Shrink(png);
    }
}
