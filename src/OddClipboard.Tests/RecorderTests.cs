using OddClipboard.Platform;

namespace OddClipboard.Tests;

public class RecorderTests : InFolder
{
    private static ClipSnapshot From(string text, string? app = null) => new(ClipContent.FromText(text)) { SourceApp = app };

    [Fact]
    public void Follows_the_rules_about_privacy()
    {
        using var history = History.InMemory();
        var settings = new Settings();
        var recorder = new Recorder(history, () => settings);
        Assert.Equal(Recorded.Kept, recorder.Add(From("hello")));
        Assert.Equal(Recorded.MarkedSecret, recorder.Add(new ClipSnapshot(ClipContent.FromText("password")) { IsSecret = true }));
        Assert.Equal(Recorded.Own, recorder.Add(new ClipSnapshot(ClipContent.FromText("ours")) { IsOwn = true }));
        settings.LeftOutApps.Add("KeePassXC.exe");
        Assert.False(recorder.Wants("keepassxc.exe"));
        Assert.Equal(Recorded.LeftOutApp, recorder.Add(From("x", "keepassxc.exe")));
        Assert.Equal(Recorded.KeptAsSecret, recorder.Add(From("4111 1111 1111 1111")));
        settings.SkipSecrets = true;
        Assert.Equal(Recorded.LooksSecret, recorder.Add(From("5555 5555 5555 4444")));
        settings.IsPaused = true;
        Assert.Equal(Recorded.Paused, recorder.Add(From("paused")));
        settings.PausedUntil = DateTime.UtcNow.AddMinutes(-1);
        Assert.Equal(Recorded.Kept, recorder.Add(From("after the pause")));
        Assert.Equal(["after the pause", "4111 1111 1111 1111", "hello"], history.Entries.Select(entry => entry.Text));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  \r\n\t ")]
    public void Nothing_is_not_kept(string text)
    {
        using var history = History.InMemory();
        Assert.Equal(Recorded.Nothing, new Recorder(history, () => new Settings()).Add(From(text)));
    }

    [Fact]
    public void Follows_what_the_user_chose()
    {
        using var history = History.InMemory();
        var settings = new Settings { LargestMegabytes = 1, KeepPictures = false, KeepFiles = false, CleanLinksAlways = true, KeepItems = 2 };
        var recorder = new Recorder(history, () => settings);
        Assert.Equal(Recorded.TooLarge, recorder.Add(From(new string('x', 2 << 20))));
        Assert.Equal(Recorded.TooLarge, recorder.Add(new ClipSnapshot(new ClipContent([])) { WasTooLarge = true }));
        Assert.Equal(Recorded.NotWanted, recorder.Add(new ClipSnapshot(new ClipContent([new(ClipFormats.Png, Png.Write(new Picture(1, 1, new byte[4])))]))));
        Assert.Equal(Recorded.NotWanted, recorder.Add(new ClipSnapshot(ClipContent.FromFiles([Folder]))));
        recorder.Add(From("https://example.com/?utm_source=a"));
        Assert.Equal("https://example.com/", history.Newest!.Text);
        recorder.Add(From("b"));
        recorder.Add(From("c"));
        Assert.Equal(["c", "b"], history.Entries.Select(entry => entry.Text));
    }

    [Fact]
    public void Without_pictures_no_empty_row_is_left_of_one()
    {
        using var history = History.InMemory();
        var recorder = new Recorder(history, () => new Settings { KeepPictures = false });
        ClipFormat png = new(ClipFormats.Png, Png.Write(new Picture(1, 1, new byte[4])));
        Assert.Equal(Recorded.NotWanted, recorder.Add(new ClipSnapshot(new ClipContent([png, new(ClipFormats.Html, "<img src='https://example.com/cat.png'>"u8.ToArray())]))));
        Assert.Equal(Recorded.Kept, recorder.Add(new ClipSnapshot(new ClipContent([png, new(ClipFormats.Html, "<p>A cat</p><img src='cat.png'>"u8.ToArray())]))));
    }

    [Fact]
    public void Finds_secrets_that_come_without_plain_text()
    {
        using var history = History.InMemory();
        var recorder = new Recorder(history, () => new Settings());
        Assert.Equal(Recorded.KeptAsSecret, recorder.Add(new ClipSnapshot(new ClipContent([new(ClipFormats.Html, "<b>4111 1111 1111 1111</b>"u8.ToArray())]))));
    }

    [Fact]
    public void Goes_on_after_a_copy_that_could_not_be_read()
    {
        using var clipboard = new StandInClipboard();
        var history = History.InMemory();
        using var keeper = new Keeper(clipboard, history, new SettingsFile(Path.Combine(Folder, "settings.json")));
        var problems = new System.Collections.Concurrent.BlockingCollection<Exception>();
        var seen = new System.Collections.Concurrent.BlockingCollection<Recorded>();
        keeper.Failed += problems.Add;
        keeper.Recorder.Done += (result, _) => seen.Add(result);
        keeper.Start();
        clipboard.Copy(new ClipSnapshot(new ClipContent([])) { Failure = new UriFormatException("odd") });
        clipboard.Copy(From("next"));
        Assert.True(problems.TryTake(out var problem, 5000));
        Assert.Equal("odd", problem.Message);
        while (seen.TryTake(out var result, 5000) && result != Recorded.Kept) { }
        Assert.Equal("next", history.Newest!.Text);
    }

    [Fact]
    public void Says_once_when_copies_can_no_longer_be_seen()
    {
        var clipboard = new StandInClipboard();
        using var keeper = new Keeper(clipboard, History.InMemory(), new SettingsFile(Path.Combine(Folder, "settings.json")));
        var said = new List<string>();
        keeper.Troubled += said.Add;
        keeper.Tidy();
        clipboard.Problem = "gone";
        keeper.Tidy();
        keeper.Tidy();
        Assert.Equal(["gone"], said);
    }

    [Fact]
    public void What_should_go_at_the_end_goes_at_the_next_start_at_the_latest()
    {
        var settings = new SettingsFile(Path.Combine(Folder, "settings.json"));
        settings.Change(all => all.ClearOnExit = true);
        var history = History.InMemory();
        history.Add(ClipContent.FromText("from before a crash"));
        history.AddSnippet("s", "stays");
        using var keeper = new Keeper(new StandInClipboard(), history, settings);
        keeper.Start();
        Assert.Equal(["stays"], history.Entries.Select(entry => entry.Text));
    }

    [Fact]
    public void Settings_that_another_program_holds_are_not_replaced()
    {
        if (!OperatingSystem.IsWindows())
            return; // elsewhere nobody can hold a file
        string path = Path.Combine(Folder, "settings.json");
        new SettingsFile(path).Change(all => all.LeftOutApps.Add("bank.exe"));
        var settings = new SettingsFile(path);
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            settings.Load();
            Assert.Empty(settings.Current.LeftOutApps);
            Assert.False(settings.Change(all => all.KeepItems = 7));
        }

        Assert.Contains("bank.exe", File.ReadAllText(path));
        Assert.True(settings.Change(all => all.KeepItems = 7));
        var again = new SettingsFile(path);
        again.Load();
        Assert.Equal((7, "bank.exe"), (again.Current.KeepItems, Assert.Single(again.Current.LeftOutApps)));
    }

    [Fact]
    public void Works_from_the_clipboard_to_the_history()
    {
        var settings = new SettingsFile(Path.Combine(Folder, "settings.json"));
        using var clipboard = new StandInClipboard();
        var history = History.InMemory();
        var seen = new System.Collections.Concurrent.BlockingCollection<Recorded>();
        using var keeper = new Keeper(clipboard, history, settings);
        keeper.Recorder.Done += (result, _) => seen.Add(result);
        keeper.Start();
        clipboard.Copy(From("a"));
        clipboard.Write(ClipContent.FromText("ours"));
        clipboard.Copy(From("b"));
        Assert.Equal([Recorded.Kept, Recorded.Own, Recorded.Kept], Enumerable.Range(0, 3).Select(_ => seen.TryTake(out var result, 5000) ? result : Recorded.Nothing));
        Assert.Equal(["b", "a"], history.Entries.Select(entry => entry.Text));
    }

    [Fact]
    public void A_pause_ends_by_itself()
    {
        var settings = new SettingsFile(Path.Combine(Folder, "settings.json"));
        settings.Change(all => (all.IsPaused, all.PausedUntil) = (true, DateTime.UtcNow.AddSeconds(-1)));
        using var keeper = new Keeper(new StandInClipboard(), History.InMemory(), settings);
        keeper.Tidy();
        Assert.False(settings.Current.IsPaused);
    }

    [Fact]
    public void Settings_survive_a_restart_and_a_broken_file()
    {
        string path = Path.Combine(Folder, "settings.json");
        var settings = new SettingsFile(path);
        settings.Load();
        Assert.True(settings.Change(all => { all.KeepItems = 50; all.LeftOutApps.Add("a.exe"); all.Place = PopupPlace.Center; }));
        var again = new SettingsFile(path);
        again.Load();
        Assert.Equal((50, "a.exe", PopupPlace.Center), (again.Current.KeepItems, again.Current.LeftOutApps[0], again.Current.Place));
        File.WriteAllText(path, "{\"KeepItems\": -5, \"UiScale\": 99, \"LeftOutApps\": null}");
        again.Load();
        Assert.Equal((0, 1.4), (again.Current.KeepItems, again.Current.UiScale));
        Assert.NotNull(again.Current.LeftOutApps);
        File.WriteAllText(path, "{broken");
        var broken = new SettingsFile(path);
        broken.Load();
        Assert.Equal(1000, broken.Current.KeepItems);
        Assert.Equal("{broken", File.ReadAllText(path + ".broken"));
    }

    [Fact]
    public void A_key_file_comes_back()
    {
        var keys = new FileKeyStore(Path.Combine(Folder, "sub", "key"));
        Assert.Null(keys.Load());
        var key = Enumerable.Range(0, 32).Select(i => (byte)i).ToArray();
        keys.Save(key);
        Assert.Equal(key, keys.Load());
        if (!OperatingSystem.IsWindows())
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(Path.Combine(Folder, "sub", "key")));
    }

    [Fact]
    public void Windows_protects_the_key()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only on Windows.");
        string path = Path.Combine(Folder, "key");
        var keys = new Platform.Windows.WindowsKeyStore(path);
        Assert.Null(keys.Load());
        var key = Enumerable.Range(0, 32).Select(i => (byte)i).ToArray();
        keys.Save(key);
        Assert.Equal(key, keys.Load());
        Assert.True(File.ReadAllBytes(path).AsSpan().IndexOf(key.AsSpan(0, 8)) < 0);
        File.WriteAllBytes(path, new byte[100]);
        Assert.Null(keys.Load());
    }
}
