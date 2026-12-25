namespace OddClipboard.Tests;

public class SyncTests : InFolder
{
    private const string Password = "correct horse";

    private sealed class Computer : IDisposable
    {
        public History History { get; } = History.InMemory();
        public SettingsFile Settings { get; }
        public FolderSync Sync { get; }

        public Computer(string folder, string name)
        {
            Settings = new SettingsFile(Path.Combine(folder, name + ".json"));
            Sync = new FolderSync(History, Settings);
        }

        public string[] Texts => [.. History.Entries.Select(entry => entry.Text)];
        public void Dispose()
        {
            Sync.Dispose();
            History.Dispose();
        }
    }

    private (Computer A, Computer B, string Shared) Two()
    {
        string shared = Directory.CreateDirectory(Path.Combine(Folder, "shared")).FullName;
        var (a, b) = (new Computer(Folder, "a"), new Computer(Folder, "b"));
        Assert.Equal(SyncFolderState.New, FolderSync.Look(shared));
        a.Sync.TurnOn(shared, Password);
        Assert.Equal(SyncFolderState.InUse, FolderSync.Look(shared));
        b.Sync.TurnOn(shared, Password);
        return (a, b, shared);
    }

    private static void Both(Computer a, Computer b)
    {
        a.Sync.Now();
        b.Sync.Now();
        a.Sync.Now();
        b.Sync.Now();
    }

    [Fact]
    public void Copies_arrive_with_everything_they_have()
    {
        var (a, b, _) = Two();
        using (a) using (b)
        {
            a.History.Add(new ClipContent([new(ClipFormats.Text, "bold"u8.ToArray()), new(ClipFormats.Html, "<b>bold</b>"u8.ToArray())]), "word.exe");
            long snippet = a.History.AddSnippet("Address", "12 Hill Street", "Home").Id;
            a.History.SetKeys(snippet, 3, 65);
            Both(a, b);
            var bold = b.History.Entries.Single(entry => entry.Text == "bold");
            Assert.Equal("word.exe", bold.SourceApp);
            Assert.Equal("<b>bold</b>", b.History.Load(bold.Id)!.Html);
            var address = b.History.Entries.Single(entry => entry.IsSnippet);
            Assert.Equal(("Address", "Home", 3u, 65u), (address.Title, address.Group, address.KeyModifiers, address.Key));
        }
    }

    [Fact]
    public void The_same_copy_on_both_is_one()
    {
        var (a, b, _) = Two();
        using (a) using (b)
        {
            a.History.Add(ClipContent.FromText("same"));
            b.History.SetPinned(b.History.Add(ClipContent.FromText("same"))!.Id, true);
            Both(a, b);
            Assert.True(Assert.Single(a.History.Entries).IsPinned);
            Assert.True(Assert.Single(b.History.Entries).IsPinned);
        }
    }

    [Fact]
    public void Deleting_and_changing_reach_the_other_one()
    {
        var (a, b, _) = Two();
        using (a) using (b)
        {
            long one = a.History.Add(ClipContent.FromText("one"))!.Id, two = a.History.Add(ClipContent.FromText("two"))!.Id;
            long snippet = a.History.AddSnippet("Reply", "Thanks").Id;
            Both(a, b);
            Assert.Equal(3, b.Texts.Length);

            a.History.Delete(one);
            a.History.Edit(two, "two, better");
            a.History.Edit(snippet, "Many thanks");
            Both(a, b);
            Assert.Equal(["Many thanks", "two, better"], b.Texts.Order());

            // And back again from the other side.
            b.History.SetGroup(b.History.Entries.Single(entry => entry.IsSnippet).Id, "Mail");
            Both(b, a);
            Assert.Equal("Mail", a.History.Find(snippet)!.Group);
        }
    }

    [Fact]
    public void What_is_brought_back_or_copied_again_stays()
    {
        var (a, b, _) = Two();
        using (a) using (b)
        {
            long id = a.History.Add(ClipContent.FromText("oops"))!.Id;
            Both(a, b);
            var deleted = a.History.Delete(id);
            a.Sync.Now();
            a.History.Restore(deleted);
            Both(a, b);
            Assert.Equal(["oops"], a.Texts);
            Assert.Equal(["oops"], b.Texts);

            a.History.Delete(a.History.Entries[0].Id);
            Both(a, b);
            Assert.Empty(b.Texts);
            b.History.Add(ClipContent.FromText("oops"));
            Both(b, a);
            Assert.Equal(["oops"], a.Texts);
        }
    }

    [Fact]
    public void Getting_old_here_deletes_nothing_there()
    {
        var (a, b, _) = Two();
        using (a) using (b)
        {
            for (int i = 0; i < 5; i++)
                a.History.Add(ClipContent.FromText("text " + i));
            Both(a, b);
            a.History.Trim(new HistoryLimits(2, 0, 0), TimeSpan.FromMinutes(1));
            Both(a, b);
            Assert.Equal(2, a.Texts.Length);
            Assert.Equal(5, b.Texts.Length);
        }
    }

    [Fact]
    public void Secrets_never_get_there_and_nothing_can_be_read()
    {
        var (a, b, shared) = Two();
        using (a) using (b)
        {
            a.History.Add(ClipContent.FromText("4111 1111 1111 1111"), onlyInMemory: true);
            a.History.Add(ClipContent.FromText("a quite ordinary sentence"), "notepad.exe");
            Both(a, b);
            Assert.Equal(["a quite ordinary sentence"], b.Texts);
            foreach (var file in Directory.GetFiles(shared, "*", SearchOption.AllDirectories))
            {
                string raw = System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(file));
                Assert.DoesNotContain("ordinary", raw);
                Assert.DoesNotContain("notepad", raw);
            }
        }
    }

    [Fact]
    public void Only_what_is_kept_when_asked_so()
    {
        var (a, b, _) = Two();
        using (a) using (b)
        {
            a.Settings.Change(all => all.SyncWhat = SyncWhat.Kept);
            a.History.Add(ClipContent.FromText("just now"));
            a.History.SetPinned(a.History.Add(ClipContent.FromText("pinned"))!.Id, true);
            Both(a, b);
            Assert.Equal(["pinned"], b.Texts);
        }
    }

    [Fact]
    public void Another_password_or_an_empty_folder_changes_nothing()
    {
        var (a, b, shared) = Two();
        using (a) using (b) using (var c = new Computer(Folder, "c"))
        {
            Assert.Throws<SyncProblem>(() => c.Sync.TurnOn(shared, "wrong password"));
            Assert.False(c.Sync.IsOn);
            a.History.Add(ClipContent.FromText("mine"));
            Both(a, b);
            Directory.Delete(Path.Combine(shared, "OddClipboard"), recursive: true);
            Assert.Throws<SyncProblem>(b.Sync.Now);
            Assert.Equal(["mine"], b.Texts);
        }
    }

    [Fact]
    public void Half_a_file_waits_until_it_is_whole()
    {
        var (a, b, shared) = Two();
        using (a) using (b)
        {
            a.History.Add(ClipContent.FromText("whole"));
            a.Sync.Now();
            string file = Assert.Single(Directory.GetFiles(Path.Combine(shared, "OddClipboard"), "*.copy"));
            var bytes = File.ReadAllBytes(file);
            File.WriteAllBytes(file, bytes[..20]);
            try { b.Sync.Now(); } catch (SyncProblem) { }
            Assert.Empty(b.Texts);
            File.WriteAllBytes(file, bytes);
            b.Sync.Now();
            Assert.Equal(["whole"], b.Texts);
        }
    }
}
