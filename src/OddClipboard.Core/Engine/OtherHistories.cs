using System.Text;
using Microsoft.Data.Sqlite;
using OddClipboard.Platform.Windows;

namespace OddClipboard;

/// <summary>Brings the copies of someone who used another app until now. Its file is only read.</summary>
public static class OtherHistories
{
    /// <summary>The seconds of Apple begin with 2001.</summary>
    private static readonly DateTime Apple = new(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private const string Unknown = "OddClipboard can't read that file. It takes its own files, and the ones of Ditto and Maccy.";

    /// <summary>Both keep their copies in a database. Our own files are something else.</summary>
    public static bool IsOne(string path)
    {
        using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var start = new byte[16];
        return file.ReadAtLeast(start, 16, throwOnEndOfStream: false) == 16 && start.AsSpan().SequenceEqual("SQLite format 3\0"u8);
    }

    /// <summary>Adds what is in the file. What is here already stays, once. Secrets are left where they are.</summary>
    /// <returns>How many copies came in.</returns>
    public static int Import(History history, string path, out int secrets)
    {
        secrets = 0;
        try
        {
            using var database = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false, DefaultTimeout = 5 }.ToString());
            database.Open();
            return Has(database, "Main") && Has(database, "Data") ? Ditto(history, database, ref secrets)
                : Has(database, "ZHISTORYITEM") && Has(database, "ZHISTORYITEMCONTENT") ? Maccy(history, database, ref secrets)
                : throw new SyncProblem(Unknown);
        }
        catch (SqliteException)
        {
            throw new SyncProblem(Unknown);
        }
    }

    private static bool Has(SqliteConnection database, string table)
    {
        using var ask = database.CreateCommand();
        ask.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $name COLLATE NOCASE";
        ask.Parameters.AddWithValue("$name", table);
        return Convert.ToInt64(ask.ExecuteScalar()) > 0;
    }

    private static bool Bring(History history, ClipContent content, DateTime copied, string? group, string? app, bool pinned, ref int secrets)
    {
        if (content.Formats.Count == 0)
            return false;
        if (content.Text is { } text && SecretFinder.Find(text) != SecretKind.None)
        {
            secrets++;
            return false;
        }

        copied = copied > DateTime.UtcNow || copied.Year < 1990 ? DateTime.UtcNow : copied;
        history.Bring(content, news =>
        {
            (news.Group, news.SourceApp, news.IsPinned) = (group, app, pinned);
            news.Copied = news.Added = news.Modified = copied;
        });
        return true;
    }

    private sealed class Row(List<(uint Id, string? Name, byte[] Data)> formats) : WindowsFormats.ISource
    {
        public IReadOnlyList<(uint Id, string? Name)> Formats => [.. formats.Select(format => (format.Id, format.Name))];

        public byte[]? Get(uint id, long largest, out bool tooLarge)
        {
            var data = formats.First(format => format.Id == id).Data;
            tooLarge = data.Length > largest;
            return tooLarge ? null : data;
        }
    }

    private static int Ditto(History history, SqliteConnection database, ref int secrets)
    {
        var clips = new List<(long Id, DateTime Copied, bool Stays, string? Group, string? Text)>();
        using (var ask = database.CreateCommand())
        {
            // The oldest first, so that the newest ends up on top.
            ask.CommandText = "SELECT clip.lID, clip.lDate, clip.lDontAutoDelete, parent.mText, clip.mText FROM Main clip LEFT JOIN Main parent ON parent.lID = clip.lParentID AND parent.bIsGroup = 1 WHERE clip.bIsGroup = 0 ORDER BY clip.lDate, clip.lID";
            using var rows = ask.ExecuteReader();
            while (rows.Read())
                clips.Add((rows.GetInt64(0), rows.IsDBNull(1) ? default : DateTime.UnixEpoch.AddSeconds(Math.Clamp(rows.GetInt64(1), 0, 4_000_000_000)), !rows.IsDBNull(2) && rows.GetInt64(2) != 0, rows.IsDBNull(3) ? null : rows.GetString(3), rows.IsDBNull(4) ? null : rows.GetString(4)));
        }

        int count = 0;
        using var read = database.CreateCommand();
        read.CommandText = "SELECT strClipBoardFormat, ooData FROM Data WHERE lParentID = $clip";
        var clip = read.Parameters.Add("$clip", SqliteType.Integer);
        foreach (var one in clips)
        {
            clip.Value = one.Id;
            var formats = new List<(uint, string?, byte[])>();
            uint next = 0xC000; // where the numbers of named forms begin
            using (var rows = read.ExecuteReader())
                while (rows.Read())
                    if (!rows.IsDBNull(0) && !rows.IsDBNull(1))
                        formats.Add(rows.GetString(0) switch
                        {
                            "CF_UNICODETEXT" => (WindowsFormats.UnicodeText, null, (byte[])rows[1]),
                            "CF_HDROP" => (WindowsFormats.FileDrop, null, (byte[])rows[1]),
                            "CF_DIB" => (WindowsFormats.DeviceIndependentBitmap, null, (byte[])rows[1]),
                            "CF_DIBV5" => (WindowsFormats.DeviceIndependentBitmap5, null, (byte[])rows[1]),
                            var name => (next++, name, (byte[])rows[1])
                        });
            var content = WindowsFormats.Read(new Row(formats), 512 << 20, remote: false, out _);
            // Very old ones have only what Ditto showed of them.
            if (content.Formats.Count == 0 && formats.Count == 0 && !string.IsNullOrWhiteSpace(one.Text))
                content = ClipContent.FromText(one.Text);
            if (Bring(history, content, one.Copied, one.Group, null, one.Stays, ref secrets))
                count++;
        }

        return count;
    }

    private static int Maccy(History history, SqliteConnection database, ref int secrets)
    {
        var clips = new List<(long Id, DateTime Copied, string? App, bool IsPinned)>();
        using (var ask = database.CreateCommand())
        {
            ask.CommandText = "SELECT Z_PK, ZLASTCOPIEDAT, ZAPPLICATION, ZPIN FROM ZHISTORYITEM ORDER BY ZLASTCOPIEDAT, Z_PK";
            using var rows = ask.ExecuteReader();
            while (rows.Read())
                clips.Add((rows.GetInt64(0), rows.IsDBNull(1) ? default : Apple.AddSeconds(Math.Clamp(rows.GetDouble(1), 0, 4e9)), rows.IsDBNull(2) ? null : rows.GetString(2), !rows.IsDBNull(3) && rows.GetString(3).Length > 0));
        }

        int count = 0;
        using var read = database.CreateCommand();
        read.CommandText = "SELECT ZTYPE, ZVALUE FROM ZHISTORYITEMCONTENT WHERE ZITEM = $clip ORDER BY Z_PK";
        var clip = read.Parameters.Add("$clip", SqliteType.Integer);
        foreach (var one in clips)
        {
            clip.Value = one.Id;
            var formats = new List<ClipFormat>();
            var files = new List<string>();
            byte[]? picture = null;
            using (var rows = read.ExecuteReader())
                while (rows.Read())
                {
                    if (rows.IsDBNull(0) || rows.IsDBNull(1) || rows[1] is not byte[] { Length: > 0 } data)
                        continue;
                    switch (rows.GetString(0))
                    {
                        case "public.utf8-plain-text": formats.Insert(0, new ClipFormat(ClipFormats.Text, data)); break;
                        case "public.html": formats.Add(new ClipFormat(ClipFormats.Html, data)); break;
                        case "public.rtf": formats.Add(new ClipFormat(ClipFormats.Rtf, data)); break;
                        case "public.file-url": files.Add(Encoding.UTF8.GetString(data).Trim('\0')); break;
                        case "public.png": picture = data; break;
                        case "public.tiff" or "public.jpeg" or "public.heic" when picture is null && OperatingSystem.IsMacOS(): picture = Platform.Mac.MacClipboard.ToPng(data); break;
                    }
                }

            if (files.Count > 0)
                formats = [new ClipFormat(ClipFormats.Files, Encoding.UTF8.GetBytes(string.Join('\n', files)))];
            else if (picture is not null && PictureFiles.TryReadSize(picture, out _, out _) && formats.All(format => format.Name != ClipFormats.Text))
                formats.Add(new ClipFormat(ClipFormats.Png, picture));
            if (Bring(history, new ClipContent(formats), one.Copied, null, one.App, one.IsPinned, ref secrets))
                count++;
        }

        return count;
    }
}
