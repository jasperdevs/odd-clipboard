using System.Text;
using Microsoft.Data.Sqlite;
using OddClipboard.Platform.Windows;

namespace OddClipboard.Tests;

/// <summary>Databases as Ditto and Maccy make them, by the source code of both.</summary>
public class OtherHistoryTests : InFolder
{
    private string Made(string name, string sql, params (string Text, object?[] Values)[] rows)
    {
        string path = Path.Combine(Folder, name);
        using var database = new SqliteConnection($"Data Source={path};Pooling=False");
        database.Open();
        using (var make = database.CreateCommand())
        {
            make.CommandText = sql;
            make.ExecuteNonQuery();
        }

        foreach (var (text, values) in rows)
        {
            using var add = database.CreateCommand();
            add.CommandText = text;
            for (int i = 0; i < values.Length; i++)
                add.Parameters.AddWithValue("$" + (char)('a' + i), values[i] ?? DBNull.Value);
            add.ExecuteNonQuery();
        }

        return path;
    }

    private static byte[] Wide(string text) => Encoding.Unicode.GetBytes(text + "\0");

    [Fact]
    public void Copies_of_Ditto_come_in_with_their_groups_and_dates()
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        const string clip = "INSERT INTO Main(lID, lDate, mText, lDontAutoDelete, bIsGroup, lParentID) VALUES($a, $b, $c, $d, $e, $f)", data = "INSERT INTO Data(lParentID, strClipBoardFormat, ooData) VALUES($a, $b, $c)";
        string path = Made("Ditto.db",
            "CREATE TABLE Main(lID INTEGER PRIMARY KEY AUTOINCREMENT, lDate INTEGER, mText TEXT, lShortCut INTEGER, lDontAutoDelete INTEGER, CRC INTEGER, bIsGroup INTEGER, lParentID INTEGER, QuickPasteText TEXT, clipOrder REAL);" +
            "CREATE TABLE Data(lID INTEGER PRIMARY KEY AUTOINCREMENT, lParentID INTEGER, strClipBoardFormat TEXT, ooData BLOB)",
            (clip, [1, now, "Work", 0, 1, -1]),
            (clip, [2, now - 20, "older", 0, 0, 1]), (data, [2, "CF_UNICODETEXT", Wide("older")]),
            (clip, [3, now - 10, "newer", 1, 0, -1]), (data, [3, "CF_UNICODETEXT", Wide("newer")]), (data, [3, "HTML Format", WindowsFormats.WriteHtml("<b>newer</b>", "https://example.com/")]),
            (clip, [4, now - 5, "a file", 0, 0, -1]), (data, [4, "CF_HDROP", WindowsFormats.WriteFiles([@"C:\Plans\House.pdf"])]),
            (clip, [5, now - 4, "a secret", 0, 0, -1]), (data, [5, "CF_UNICODETEXT", Wide("4111 1111 1111 1111")]));

        Assert.True(OtherHistories.IsOne(path));
        using var history = History.InMemory();
        Assert.Equal(3, OtherHistories.Import(history, path, out _));
        Assert.Equal(["House.pdf", "newer", "older"], history.Entries.Select(entry => entry.Text.Contains("House", StringComparison.Ordinal) ? "House.pdf" : entry.Text));
        var (newer, older) = (history.Entries[1], history.Entries[2]);
        Assert.True(newer.IsPinned);
        Assert.Contains("<b>newer</b>", Encoding.UTF8.GetString(history.Load(newer.Id)!.Get(ClipFormats.Html)!), StringComparison.Ordinal);
        Assert.Equal("Work", older.Group);
        Assert.Equal(now - 20, new DateTimeOffset(older.Copied).ToUnixTimeSeconds());
        // A second time changes nothing.
        OtherHistories.Import(history, path, out _);
        Assert.Equal(3, history.Entries.Count);
    }

    [Fact]
    public void Copies_of_Maccy_come_in_with_their_apps_and_pins()
    {
        double now = (DateTime.UtcNow - new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        const string item = "INSERT INTO ZHISTORYITEM VALUES($a, $b, $c, $d)", content = "INSERT INTO ZHISTORYITEMCONTENT(ZITEM, ZTYPE, ZVALUE) VALUES($a, $b, $c)";
        string path = Made("Storage.sqlite",
            "CREATE TABLE ZHISTORYITEM(Z_PK INTEGER PRIMARY KEY, ZLASTCOPIEDAT TIMESTAMP, ZAPPLICATION VARCHAR, ZPIN VARCHAR);" +
            "CREATE TABLE ZHISTORYITEMCONTENT(Z_PK INTEGER PRIMARY KEY, ZITEM INTEGER, ZTYPE VARCHAR, ZVALUE BLOB)",
            (item, [1, now - 9, "com.apple.Notes", "b"]), (content, [1, "public.rtf", "{\\rtf1 hi}"u8.ToArray()]), (content, [1, "public.utf8-plain-text", "hi"u8.ToArray()]),
            (item, [2, now - 8, null, null]), (content, [2, "public.file-url", "file:///Users/a/One.txt"u8.ToArray()]), (content, [2, "public.file-url", "file:///Users/a/Two.txt"u8.ToArray()]));

        using var history = History.InMemory();
        Assert.Equal(2, OtherHistories.Import(history, path, out _));
        Assert.Equal(ClipKind.Files, history.Entries[0].Kind);
        Assert.Equal(2, history.Load(history.Entries[0].Id)!.Files.Count);
        Assert.Equal(("hi", "com.apple.Notes", true), (history.Entries[1].Text, history.Entries[1].SourceApp, history.Entries[1].IsPinned));
    }

    [Fact]
    public void A_history_of_years_stays_after_it_was_added()
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        string path = Made("Ditto.db",
            "CREATE TABLE Main(lID INTEGER PRIMARY KEY, lDate INTEGER, mText TEXT, lDontAutoDelete INTEGER, bIsGroup INTEGER, lParentID INTEGER);" +
            "CREATE TABLE Data(lID INTEGER PRIMARY KEY, lParentID INTEGER, strClipBoardFormat TEXT, ooData BLOB);" +
            $"WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 1500) INSERT INTO Main SELECT i, {now} - i * 43200, 'clip ' || i, 0, 0, -1 FROM n",
            ("INSERT INTO Main VALUES(9000, $a, 'secret', 0, 0, -1)", [now]), ("INSERT INTO Data VALUES(1, 9000, 'CF_UNICODETEXT', $a)", [Wide("4111 1111 1111 1111")]));
        using var history = History.InMemory();
        var settings = new SettingsFile(Path.Combine(Folder, "settings.json"));
        history.Add(ClipContent.FromText("clip 1"));

        var added = HistoryFile.Add(history, settings, path, null);

        Assert.Equal(new HistoryFile.Added(1500, 1499, 1, true, true), added);
        Assert.Equal((5000, 0, 512), (settings.Current.KeepItems, settings.Current.KeepDays, settings.Current.KeepMegabytes));
        Assert.Equal(0, history.Trim(settings.Current.Limits, TimeSpan.FromMinutes(10)));
        // Again, nothing is new, and the limits are left alone.
        Assert.Equal((0, false), HistoryFile.Add(history, settings, path, null) is var again ? (again.New, again.IsRoomier) : default);
        // What a lower limit would cost is said before.
        Assert.Equal(1400, history.CountOver(new HistoryLimits(100, 0, 0)));
        Assert.Equal(1400, history.Trim(new HistoryLimits(100, 0, 0), TimeSpan.FromMinutes(10)));
    }

    [Fact]
    public void Another_database_is_turned_down_and_not_changed()
    {
        string path = Made("other.db", "CREATE TABLE Things(a)");
        var before = File.ReadAllBytes(path);
        using var history = History.InMemory();
        Assert.Throws<SyncProblem>(() => OtherHistories.Import(history, path, out _));
        Assert.Equal(before, File.ReadAllBytes(path));
        File.WriteAllText(Path.Combine(Folder, "words.txt"), "hello");
        Assert.False(OtherHistories.IsOne(Path.Combine(Folder, "words.txt")));
    }
}
