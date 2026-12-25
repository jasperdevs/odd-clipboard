using System.Text;

namespace OddClipboard.Tests;

/// <summary>A folder of its own for a test, gone afterwards.</summary>
public abstract class InFolder : IDisposable
{
    protected string Folder { get; } = Directory.CreateTempSubdirectory("oddclipboard-test-").FullName;
    protected static ClipContent Text(string text) => ClipContent.FromText(text);

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        Directory.Delete(Folder, recursive: true);
    }
}

public class HistoryTests : InFolder
{
    private readonly MemoryKeyStore _keys = new();
    private History Open() => History.Open(Folder, _keys);
    private static readonly TimeSpan TenMinutes = TimeSpan.FromMinutes(10);

    [Fact]
    public void What_the_disk_did_not_delete_is_not_called_deleted()
    {
        using var history = Open();
        history.Add(Text("secret"), "bank.exe");
        history.Add(Text("other"), "notepad.exe");
        using (var other = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={Path.Combine(Folder, "history.db")};Pooling=False"))
        {
            other.Open();
            using var command = other.CreateCommand();
            command.CommandText = "BEGIN IMMEDIATE";
            command.ExecuteNonQuery();
            Assert.False(history.DeleteFrom("bank.exe"));
            Assert.False(history.Clear());
            Assert.Equal(2, history.Copies.Count());
        }

        Assert.True(history.DeleteFrom("bank.exe"));
        Assert.Equal("other", Assert.Single(history.Copies).Text);
        Assert.True(history.Clear());
        Assert.Empty(history.Copies);
    }

    [Fact]
    public void Everything_is_there_after_a_restart()
    {
        var content = new ClipContent([
            new(ClipFormats.Text, "Hello 👋"u8.ToArray()), new(ClipFormats.Html, "<b>Hello</b>"u8.ToArray()), new(ClipFormats.Native("win", "Csv"), [1, 0, 255])]);
        using (var history = Open())
        {
            Assert.Equal(HistoryStart.Fine, history.Start);
            history.Add(Text("first"), "notepad.exe");
            history.Add(content, "word.exe");
            history.AddSnippet("Mail", "Kind regards", "Work");
        }

        using var again = Open();
        Assert.Equal(["Hello 👋", "first"], again.Copies.Select(entry => entry.Text));
        var entry = again.Newest!;
        Assert.True(entry.IsFormatted);
        Assert.Equal("word.exe", entry.SourceApp);
        Assert.Equal(content.Formats.Select(format => (format.Name, Convert.ToHexString(format.Data))), again.Load(entry.Id)!.Formats.Select(format => (format.Name, Convert.ToHexString(format.Data))));
        var snippet = Assert.Single(again.Entries, item => item.IsSnippet);
        Assert.Equal(("Mail", "Work"), (snippet.Title, snippet.Group));
    }

    [Fact]
    public void Nothing_readable_is_on_the_disk()
    {
        const string words = "unmistakable-words-4711", app = "verysecretprogram.exe";
        using (var history = Open())
            history.Add(new ClipContent([new(ClipFormats.Text, Encoding.UTF8.GetBytes(words)), new(ClipFormats.Html, Encoding.UTF8.GetBytes($"<i>{words}</i>"))]), app);
        foreach (var file in Directory.GetFiles(Folder))
        {
            var text = Encoding.Latin1.GetString(File.ReadAllBytes(file));
            Assert.DoesNotContain(words, text);
            Assert.DoesNotContain(app, text);
            Assert.DoesNotContain("text/html", text);
        }
    }

    [Fact]
    public void What_looks_secret_never_gets_to_the_disk()
    {
        using (var history = Open())
        {
            var entry = history.Add(Text("4111 1111 1111 1111"), null, onlyInMemory: true)!;
            Assert.True(entry.IsSensitive);
            Assert.Equal("4111 1111 1111 1111", history.Load(entry.Id)!.Text);
        }

        using var again = Open();
        Assert.Empty(again.Entries);
    }

    [Fact]
    public void Secrets_go_after_a_while_unless_they_are_pinned()
    {
        using var history = Open();
        history.Add(Text("one"), null, onlyInMemory: true);
        var pinned = history.Add(Text("two"), null, onlyInMemory: true)!;
        history.SetPinned(pinned.Id, true);
        history.Trim(new HistoryLimits(), TimeSpan.FromTicks(-1));
        Assert.Equal(["two"], history.Entries.Select(entry => entry.Text));
        history.Dispose();
        using var again = Open();
        Assert.Equal("two", again.Load(Assert.Single(again.Entries).Id)!.Text);
    }

    [Fact]
    public void The_same_copy_moves_up_and_is_there_once()
    {
        using var history = Open();
        var first = history.Add(Text("a"))!;
        history.Add(Text("b"));
        history.Add(Text("a"));
        Assert.Equal(["a", "b"], history.Entries.Select(entry => entry.Text));
        Assert.Equal(first.Id, history.Newest!.Id);
    }

    [Fact]
    public void The_last_formatting_of_the_same_words_counts()
    {
        using var history = Open();
        history.Add(new ClipContent([new(ClipFormats.Text, "a"u8.ToArray()), new(ClipFormats.Html, "<b>a</b>"u8.ToArray())]));
        history.Add(new ClipContent([new(ClipFormats.Text, "a"u8.ToArray()), new(ClipFormats.Html, "<i>a</i>"u8.ToArray())]));
        Assert.Equal("<i>a</i>", history.Load(Assert.Single(history.Entries).Id)!.Html);
        history.Add(Text("a"));
        Assert.False(Assert.Single(history.Entries).IsFormatted);
    }

    [Fact]
    public void Limits_leave_pinned_ones_and_snippets_alone()
    {
        using var history = Open();
        var pinned = history.Add(Text("pinned"))!;
        history.SetPinned(pinned.Id, true);
        history.AddSnippet("s", "snippet");
        for (int i = 0; i < 10; i++)
            history.Add(Text($"copy {i}"));
        Assert.Equal(7, history.Trim(new HistoryLimits(Items: 3), TenMinutes));
        Assert.Equal(["copy 9", "copy 8", "copy 7", "snippet", "pinned"], history.Entries.Select(entry => entry.Text));
        history.Trim(new HistoryLimits(Items: 0, Days: 0, Bytes: 6), TenMinutes); // the newest, and one more with 6
        Assert.Equal(2, history.Copies.Count(entry => !entry.IsPinned));
        history.Trim(new HistoryLimits(Items: 0, Days: 0, Bytes: 1), TenMinutes);
        Assert.Equal("copy 9", Assert.Single(history.Copies, entry => !entry.IsPinned).Text);
    }

    [Fact]
    public void One_large_copy_does_not_push_out_all_the_others()
    {
        using var history = History.InMemory();
        history.Add(Text("a"));
        history.Add(Text("b"));
        history.Add(Text(new string('x', 5000)));
        Assert.Equal(0, history.Trim(new HistoryLimits(Items: 0, Days: 0, Bytes: 100), TenMinutes));
    }

    [Fact]
    public void Forgets_what_was_copied_last_and_not_what_was_pasted_last()
    {
        using (var history = Open())
        {
            var old = history.Add(Text("old"))!;
            history.Add(Text("the password"));
            history.MarkPasted(old.Id, moveUp: true);
            Assert.Equal("old", history.Newest!.Text);
        }

        using var again = Open();
        Assert.True(again.ForgetNewest());
        Assert.Equal(["old"], again.Entries.Select(entry => entry.Text));
        Assert.True(again.ForgetNewest());
        Assert.False(again.ForgetNewest());
    }

    [Fact]
    public void A_clock_that_jumps_does_not_empty_the_history_at_once()
    {
        using var history = History.InMemory();
        history.Add(Text("a"));
        var now = DateTime.UtcNow;
        long hour = (long)TimeSpan.FromHours(1).TotalMilliseconds;
        Assert.True(history.Believes(now, 0));
        Assert.False(history.Believes(now.AddYears(5), 1000));
        Assert.False(history.Believes(now.AddYears(5).AddMinutes(1), 60_000));
        Assert.True(history.Believes(now.AddYears(5).AddHours(1), 1000 + hour));
    }

    [Fact]
    public void Changing_one_that_is_gone_says_so()
    {
        using var history = Open();
        long id = history.Add(Text("a"))!.Id;
        Assert.True(history.Edit(id, "b"));
        history.Delete(id);
        Assert.False(history.Edit(id, "c"));
    }

    [Fact]
    public void A_key_that_cannot_be_opened_is_kept()
    {
        string path = Path.Combine(Folder, "history.key");
        using (var history = History.Open(Folder, new FileKeyStore(path)))
            history.Add(Text("old"));
        var damaged = File.ReadAllBytes(path)[..5];
        File.WriteAllBytes(path, damaged);
        using (var history = History.Open(Folder, new FileKeyStore(path)))
        {
            Assert.Equal(HistoryStart.StartedOver, history.Start);
            history.Add(Text("new"));
        }

        Assert.Equal(damaged, File.ReadAllBytes(Assert.Single(Directory.GetFiles(Folder, "history-unreadable-*.key"))));
        using var again = History.Open(Folder, new FileKeyStore(path));
        Assert.Equal("new", Assert.Single(again.Entries).Text);
    }

    [Fact]
    public void Letters_that_are_none_do_no_harm()
    {
        using var history = Open();
        foreach (var odd in (string[])["a\uFFFEb", "a\uD800b", "\uDC00", "x\uFFFF", "\uFDD0"])
        {
            Assert.NotNull(history.Add(Text(odd)));
            _ = TextRules.Fold(odd);
        }

        Assert.Equal("ab", TextRules.Fold("ÀB"));
    }

    [Fact]
    public void Deleted_ones_can_come_back()
    {
        using var history = Open();
        history.Add(Text("a"));
        var b = history.Add(Text("b"))!;
        history.SetPinned(b.Id, true);
        history.Add(Text("c"));
        var deleted = history.Delete(b.Id);
        Assert.Equal(["c", "a"], history.Entries.Select(entry => entry.Text));
        history.Restore(deleted);
        history.Restore(deleted);
        Assert.Equal(["c", "b", "a"], history.Entries.Select(entry => entry.Text));
        history.Dispose();
        using var again = Open();
        Assert.Equal(["c", "b", "a"], again.Entries.Select(entry => entry.Text));
        Assert.True(again.Entries[1].IsPinned);
    }

    [Fact]
    public void Edited_text_loses_its_old_forms()
    {
        using var history = Open();
        var entry = history.Add(new ClipContent([new(ClipFormats.Text, "old"u8.ToArray()), new(ClipFormats.Html, "<b>old</b>"u8.ToArray())]))!;
        history.Edit(entry.Id, "https://example.com");
        Assert.Equal(ClipKind.Link, entry.Kind);
        Assert.Equal([ClipFormats.Text], history.Load(entry.Id)!.Formats.Select(format => format.Name));
        history.Add(Text("old"));
        Assert.Equal(2, history.Entries.Count);
    }

    [Fact]
    public void Clearing_and_forgetting()
    {
        using var history = Open();
        history.SetGroup(history.Add(Text("grouped"))!.Id, " Work ");
        history.AddSnippet("s", "snippet");
        history.Add(Text("a"));
        history.Add(Text("oops"));
        Assert.True(history.ForgetNewest());
        Assert.Equal("a", history.Newest!.Text);
        Assert.Equal(["Work"], history.Groups);
        history.Clear();
        Assert.Equal(["snippet", "grouped"], history.Entries.Select(entry => entry.Text));
        history.Clear(keepPinned: false);
        Assert.Equal("snippet", Assert.Single(history.Entries).Text);
        Assert.False(history.ForgetNewest());
    }

    [Fact]
    public void Deletes_everything_of_one_program()
    {
        using var history = Open();
        history.Add(Text("a"), "Bank.exe");
        history.Add(Text("b"), "other.exe");
        history.DeleteFrom("bank.exe");
        Assert.Equal("b", Assert.Single(history.Entries).Text);
    }

    [Fact]
    public void A_file_with_a_lost_key_is_put_aside()
    {
        using (var history = Open())
            history.Add(Text("a"));
        using (var other = History.Open(Folder, new MemoryKeyStore()))
        {
            Assert.Equal(HistoryStart.StartedOver, other.Start);
            Assert.Empty(other.Entries);
            Assert.NotNull(other.Add(Text("b")));
        }

        Assert.Contains(Directory.GetFiles(Folder), file => Path.GetFileName(file).StartsWith("history-unreadable-"));
    }

    [Fact]
    public void A_file_of_another_key_is_put_aside()
    {
        using (var history = Open())
            history.Add(Text("a"));
        var wrong = new MemoryKeyStore();
        wrong.Save(new byte[32]);
        using var other = History.Open(Folder, wrong);
        Assert.Equal(HistoryStart.StartedOver, other.Start);
        Assert.Empty(other.Entries);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    [InlineData(50_000)]
    public void A_broken_file_is_put_aside(int length)
    {
        _keys.Save(new byte[32]);
        var junk = new byte[length];
        new Random(1).NextBytes(junk);
        File.WriteAllBytes(Path.Combine(Folder, "history.db"), junk);
        using var history = Open();
        // An empty file is a new database for SQLite.
        Assert.Equal(length == 0 ? HistoryStart.Fine : HistoryStart.StartedOver, history.Start);
        history.Add(Text("works"));
        Assert.Equal("works", history.Load(history.Newest!.Id)!.Text);
    }

    [Fact]
    public void A_damaged_part_costs_only_that_copy()
    {
        using (var history = Open())
            for (int i = 0; i < 3; i++)
                history.Add(Text($"copy {i}"));
        using (var file = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={Path.Combine(Folder, "history.db")};Pooling=False"))
        {
            file.Open();
            using var command = file.CreateCommand();
            command.CommandText = "UPDATE clips SET about = x'00112233' WHERE id = 1; UPDATE formats SET data = x'0011' WHERE clip = 2;";
            command.ExecuteNonQuery();
        }

        using var again = Open();
        Assert.Equal(HistoryStart.Fine, again.Start);
        Assert.Equal(["copy 2", "copy 1"], again.Entries.Select(entry => entry.Text));
        Assert.Null(again.Load(2));
        Assert.Equal("copy 2", again.Load(3)!.Text);
    }

    private sealed class LockedKeys : IKeyStore
    {
        public KeyPlace Place => KeyPlace.System;
        public byte[]? Load() => throw new KeyUnavailableException("locked");
        public void Save(byte[] key) => throw new KeyUnavailableException("locked");
    }

    [Fact]
    public void A_locked_keyring_leaves_the_file_alone()
    {
        using (var history = Open())
            history.Add(Text("a"));
        using (var locked = History.Open(Folder, new LockedKeys()))
        {
            Assert.Equal(HistoryStart.OnlyInMemory, locked.Start);
            locked.Add(Text("b"));
            Assert.Equal("b", locked.Load(locked.Newest!.Id)!.Text);
        }

        using var again = Open();
        Assert.Equal("a", Assert.Single(again.Entries).Text);
    }

    [Fact]
    public void A_history_another_program_holds_is_only_in_memory()
    {
        string path = Path.Combine(Folder, "file");
        File.WriteAllText(path, "");
        // Not a folder at all, so nothing can be written there.
        using var history = History.Open(path, _keys);
        Assert.Equal(HistoryStart.OnlyInMemory, history.Start);
    }

    [Fact]
    public void Large_copies_come_back_whole()
    {
        var data = new byte[20 << 20];
        new Random(3).NextBytes(data);
        var text = Convert.ToBase64String(data);
        using (var history = Open())
            history.Add(Text(text));
        using var again = Open();
        Assert.Equal(History.SearchableLength, again.Newest!.Text.Length);
        Assert.True(again.Load(again.Newest.Id)!.Text == text);
        again.Clear();
        again.Dispose();
        // The space is given back.
        Assert.True(new FileInfo(Path.Combine(Folder, "history.db")).Length < 1 << 20);
    }

    [Fact]
    public void Pictures_have_a_small_version()
    {
        using var history = Open();
        var pixels = new byte[1600 * 1200 * 4];
        new Random(2).NextBytes(pixels);
        var entry = history.Add(new ClipContent([new(ClipFormats.Png, Png.Write(new Picture(1600, 1200, pixels)))]))!;
        Assert.Equal((ClipKind.Image, 1600, 1200), (entry.Kind, entry.Width, entry.Height));
        Assert.True(Png.TryReadSize(history.LoadThumbnail(entry.Id), out int width, out int height));
        Assert.Equal((480, 360), (width, height));
    }

    [Fact]
    public void Many_threads_at_once()
    {
        using var history = Open();
        Parallel.For(0, 200, i =>
        {
            var entry = history.Add(Text($"copy {i % 50}"));
            history.Load(entry!.Id);
            _ = Searcher.Find(history.Entries, "copy");
            if (i % 7 == 0)
                history.Delete(entry.Id);
            history.SetPinned(entry.Id, i % 2 == 0);
        });
        Assert.Equal(history.Entries.Count, history.Entries.Select(entry => entry.Text).Distinct().Count());
    }
}
