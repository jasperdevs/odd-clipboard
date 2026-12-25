using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using OddClipboard.Commands;
using OddClipboard.Platform;

namespace OddClipboard.Tests;

/// <summary>Every command, through a pipe like the one to the open app.</summary>
public class CommandLineTests : InFolder
{
    private sealed class TestIo(string folder, byte[]? input) : ICommandIo
    {
        public MemoryStream Output { get; } = new();
        public List<string> Notes { get; } = [];
        public List<string> Questions { get; } = [];
        public bool? Answer { get; init; }
        public string Folder => folder;
        public bool ShowsOutput { get; init; }
        public bool HasInput => input is not null;
        public bool CanAsk => Answer is not null;
        public void Write(ReadOnlySpan<byte> bytes) => Output.Write(bytes);
        public void Note(string line) => Notes.Add(line);
        public byte[] ReadInput(long most) => ConsoleIo.ReadAll(new MemoryStream(input ?? []), most);

        public bool Ask(string question)
        {
            Questions.Add(question);
            return Answer == true;
        }
    }

    private sealed class TestPlace(string folder) : ICommandPlace
    {
        public History Kept { get; } = OddClipboard.History.InMemory();
        public List<string> Told { get; } = [];
        public StandInClipboard Board { get; } = new();
        public bool IsOpen { get; set; } = true;
        public string? Newest { get; set; }
        public string Version => "1.2.3";
        public string DataFolder => folder;
        public string LogFolder => Path.Combine(folder, "logs");
        public string News => "Better things";
        public SettingsFile Settings { get; } = new(Path.Combine(folder, "settings.json"));
        public History History(bool toChange) => Kept;
        public IClipboard Clipboard => Board;
        public string? Problem => null;
        public bool IsDiskFull { get; set; }

        public void CheckSaved()
        {
            if (IsDiskFull)
                throw new CommandProblem("That couldn't be saved: the disk is full.");
        }

        public StandInPaster Keys { get; } = new();
        private Pasting? _pasting;
        public PasteResult Paste(Func<Pasting, PasteTarget, PasteResult> paste) => paste(_pasting ??= new Pasting(Board, Keys, Kept, Settings) { BetweenPastes = TimeSpan.Zero }, new PasteTarget(1, "editor", null));

        public IReadOnlyList<string> TakeSettings(string? changed)
        {
            Told.Add("settings");
            return [];
        }

        public void PasteInTurn(IReadOnlyList<long> ids) => Told.Add("in turn " + string.Join(' ', ids));
        private FolderSync? _sync;
        public FolderSync? Sync => IsOpen ? _sync ??= new FolderSync(Kept, Settings) : null;
        public void Show() => Told.Add("show");
        public void ShowSettings(string? page) => Told.Add((page ?? "settings") + " window");
        public void Start() => Told.Add("start");
        public void Quit() => Told.Add("quit");
        public void Open(string address) => Told.Add("open " + address);
        public string? FindUpdate() => Newest;
        public void InstallUpdate() => Told.Add("update");
    }

    private readonly TestPlace _place;
    private History History => _place.Kept;
    public CommandLineTests() => _place = new TestPlace(Folder);

    private (int Code, string Output, string Notes) Run(params string[] arguments) => RunWith(new TestIo(Folder, null), arguments);
    private (int Code, string Output, string Notes) Pipe(string input, params string[] arguments) => RunWith(new TestIo(Folder, Encoding.UTF8.GetBytes(input)), arguments);

    private (int Code, string Output, string Notes) RunWith(TestIo io, params string[] arguments)
    {
        string name = "clipboard-" + Guid.NewGuid().ToString("N")[..16]; // a Mac only takes short ones
        using var app = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        using var terminal = new NamedPipeClientStream(".", name, PipeDirection.InOut);
        var answering = Task.Run(() =>
        {
            app.WaitForConnection();
            Talk.Answer(app, (words, far) => CommandLine.Run(words, far, _place));
        });
        terminal.Connect(5000);
        int code = Talk.Send(terminal, arguments, io);
        Assert.True(answering.Wait(5000));
        return (code, Encoding.UTF8.GetString(io.Output.ToArray()), string.Join("\n", io.Notes));
    }

    private long Add(string text, string app = "notepad.exe") => History.Add(ClipContent.FromText(text), app)!.Id;

    [Fact]
    public void Copies_are_listed_found_and_read()
    {
        Add("Grüße aus Köln");
        long id = Add("second\nline", "word.exe");
        Add("https://example.com/a");
        History.AddSnippet("Mail", "Kind regards");
        var list = Run("list").Output;
        Assert.Contains("second line", list);
        Assert.DoesNotContain("Mail", list);
        Assert.Single(Run("list", "1").Output.Trim().Split('\n'));
        Assert.Contains("example.com", Run("list", "--kind", "link").Output);
        Assert.DoesNotContain("second", Run("list", "--kind=link").Output);
        Assert.DoesNotContain("example.com", Run("list", "--app", "word").Output);
        Assert.Contains("Mail: Kind regards", Run("snippets").Output);
        Assert.Contains("Grüße", Run("search", "gruse").Output);
        Assert.Equal(ExitCode.Failed, Run("search", "nothinglikethis").Code);
        Assert.Equal("second\nline", Run("get", id.ToString()).Output);
        Assert.Equal("Kind regards", Run("get", "mail").Output);
        Assert.Equal("KIND REGARDS", Run("get", "Mail", "--change", "upper").Output);
        Assert.Equal("https://example.com/a", Run("get", "newest").Output);
        Assert.Equal(ExitCode.Failed, Run("get", "999").Code);
    }

    [Fact]
    public void Json_has_all_a_script_needs()
    {
        long id = Add("one \"two\"");
        using var list = JsonDocument.Parse(Run("list", "--json").Output);
        var one = list.RootElement;
        Assert.Equal((id, "text", "one \"two\"", "notepad.exe", false), (one.GetProperty("id").GetInt64(), one.GetProperty("kind").GetString(), one.GetProperty("text").GetString(), one.GetProperty("app").GetString(), one.GetProperty("pinned").GetBoolean()));
        var (code, output, notes) = Run("pin", "newest", "--json");
        Assert.Equal((0, ""), (code, notes));
        Assert.Equal(id, JsonDocument.Parse(output).RootElement.GetProperty("id").GetInt64());
        Run("group", "Work", id.ToString());
        Run("snippet", "Mail", "Kind regards");
        Run("leave-out", "secret.exe");
        foreach (var command in new[] { "list", "status", "settings", "groups", "snippets", "leave-out", "update", "news", "log" })
        {
            var lines = Run(command, "--json").Output.TrimEnd('\n').Split('\n');
            foreach (var line in lines)
                JsonDocument.Parse(line).Dispose();
            Assert.Equal(command == "settings" ? SettingName.All.Count : lines.Length, lines.Length);
        }

        Assert.Equal("", Run("list", "--json", "--group", "none").Output);
    }

    [Fact]
    public void Secrets_stay_hidden_until_somebody_asks()
    {
        const string card = "4111 1111 1111 1111";
        Assert.Contains("hidden", Run("add", card).Notes);
        long id = History.Newest!.Id;
        Assert.True(id < 0);
        foreach (string[] command in new string[][] { ["list"], ["list", "--json"], ["search", "4111"], ["delete", id.ToString(), "--dry-run"] })
            Assert.DoesNotContain("4111", Run(command).Output);
        Assert.Contains("[hidden]", Run("list").Output);
        var (code, output, _) = Run("get", id.ToString());
        Assert.Equal((ExitCode.NeedsYes, ""), (code, output));
        Assert.Equal(card, Run("get", id.ToString(), "--secrets").Output);
        Assert.Contains("4111", Run("list", "--secrets").Output);

        _place.IsOpen = false; // nothing would remember it
        Assert.Equal(ExitCode.Failed, Run("add", card).Code);
        Assert.Equal(ExitCode.Done, Run("add", card, "--pin").Code);
    }

    [Fact]
    public void Files_are_never_overwritten_without_a_yes()
    {
        long id = Add("new");
        string file = Path.Combine(Folder, "out.txt");
        Assert.Equal((0, file + "\n", ""), Run("get", id.ToString(), "-o", "out.txt"));
        Assert.Equal("new", File.ReadAllText(file));
        File.WriteAllText(file, "mine");
        Assert.Equal(ExitCode.NeedsYes, Run("get", id.ToString(), "-o", "out.txt").Code);
        var asked = new TestIo(Folder, null) { Answer = false };
        Assert.Equal(ExitCode.NeedsYes, RunWith(asked, "get", id.ToString(), "-o", "out.txt").Code);
        Assert.Single(asked.Questions);
        Assert.Equal("mine", File.ReadAllText(file));
        Assert.Equal(0, Run("get", id.ToString(), "-o", "out.txt", "--yes").Code);
        Assert.Equal("new", File.ReadAllText(file));
        Assert.Equal(ExitCode.Failed, Run("get", id.ToString(), "-o", "missing/out.txt").Code);
        Assert.DoesNotContain(Directory.GetFiles(Folder), one => one.Contains(".oddclipboard-"));
    }

    [Fact]
    public void Texts_pictures_and_files_are_kept_from_the_terminal()
    {
        var (code, id, notes) = Pipe("from a pipe\n", "add");
        Assert.Equal((0, History.Newest!.Id + "\n", ""), (code, id, notes));
        Assert.Equal("from a pipe", Run("get", "newest").Output);
        Assert.Equal(0, Run("add", "see", "you").Code);
        Assert.Equal("see you", Run("get", "newest").Output);
        var picture = Png.Write(new Picture(2, 1, [1, 2, 3, 255, 4, 5, 6, 255]));
        Assert.Equal(0, RunWith(new TestIo(Folder, picture), "add", "--copy").Code);
        Assert.Equal(ClipKind.Image, History.Newest!.Kind);
        Assert.NotNull(_place.Board.Content!.Get(ClipFormats.Png));
        Assert.Equal(0, Run("get", "newest", "-o", "p.png").Code);
        Assert.Equal(History.Load(History.Newest.Id)!.Get(ClipFormats.Png), File.ReadAllBytes(Path.Combine(Folder, "p.png")));
        // Bytes of a picture would only make a mess of a terminal.
        Assert.Equal(ExitCode.NotUnderstood, RunWith(new TestIo(Folder, null) { ShowsOutput = true }, "get", "newest").Code);
        File.WriteAllText(Path.Combine(Folder, "a 1.txt"), "");
        File.WriteAllText(Path.Combine(Folder, "a 2.txt"), "");
        Assert.Equal(0, Run("add", "--files", "a*.txt").Code);
        Assert.Equal([Path.Combine(Folder, "a 1.txt"), Path.Combine(Folder, "a 2.txt")], History.Load(History.Newest!.Id)!.Files!);
        Assert.Equal(ExitCode.Failed, Run("add", "--files", "none*.txt").Code);
        Assert.Equal(0, Pipe("a 2.txt\r\na 1.txt\n", "add", "--files-from", "-").Code);
        Assert.Equal(Path.Combine(Folder, "a 2.txt"), History.Load(History.Newest!.Id)!.Files![0]);
        Assert.Equal(ExitCode.Failed, Pipe("  \n", "add").Code);
        Assert.Equal(ExitCode.NotUnderstood, Run("add").Code);
        Assert.Equal(ExitCode.Failed, RunWith(new TestIo(Folder, [0xFF, 0xFE, 0x00]), "add").Code);
    }

    [Fact]
    public void Copies_are_edited_pinned_and_put_in_groups()
    {
        long one = Add("one"), two = Add("two");
        Assert.Equal(0, Run("edit", one.ToString(), "changed", "text").Code);
        Assert.Equal("changed text", History.Load(one)!.Text);
        Assert.Equal(0, Pipe("piped\n", "edit", one.ToString(), "-").Code);
        Assert.Equal("piped", History.Load(one)!.Text);
        Run("pin", one.ToString(), two.ToString());
        Assert.True(History.Find(one)!.IsPinned && History.Find(two)!.IsPinned);
        Run("unpin", two.ToString());
        Assert.False(History.Find(two)!.IsPinned);
        Run("group", "Work", one.ToString());
        Assert.Contains("1  Work", Run("groups").Output);
        Assert.Contains("piped", Run("list", "--group", "work").Output);
        Run("ungroup", one.ToString());
        Assert.Null(History.Find(one)!.Group);
        Run("snippet", "Address", "12 Hill Street", "--keys", "Ctrl+Alt+J");
        // Another one doesn't take its shortcut away.
        Assert.Contains("\"Address\" already has", Run("snippet", "Phone", "555 0100", "--keys", "Ctrl+Alt+J").Notes);
        Assert.DoesNotContain(History.Entries, entry => entry.Title == "Phone");
        Run("snippet", "address", "14 Hill Street", "--group", "Home");
        var snippet = Assert.Single(History.Entries, entry => entry.IsSnippet);
        Assert.Equal(("14 Hill Street", "Home"), (snippet.Text, snippet.Group));
        Assert.Equal(0, Run("edit", "address", "--name", "Home address").Code);
        Assert.Equal("Home address", History.Find(snippet.Id)!.Title);
    }

    [Fact]
    public void Deleting_needs_a_yes()
    {
        long one = Add("one"), two = Add("two");
        Run("pin", one.ToString());
        Assert.Equal(ExitCode.NeedsYes, Run("delete", two.ToString()).Code);
        Assert.Equal(0, Run("delete", two.ToString(), "--dry-run").Code);
        Assert.NotNull(History.Find(two));
        Assert.Equal(0, RunWith(new TestIo(Folder, null) { Answer = true }, "delete", two.ToString()).Code);
        Assert.Null(History.Find(two));
        Add("three");
        Assert.Equal(0, Run("forget").Code);
        Assert.Equal(one, Assert.Single(History.Copies).Id);
        Add("four");
        Assert.Equal(ExitCode.NeedsYes, Run("clear").Code);
        Assert.Contains("1 copy", Run("clear", "--dry-run").Output);
        Run("clear", "--yes");
        Assert.Equal(one, Assert.Single(History.Copies).Id);
        Run("clear", "--yes", "--pinned");
        Assert.Empty(History.Copies);
    }

    [Fact]
    public void Copies_go_to_the_clipboard_and_into_the_window_in_front()
    {
        long one = Add("one"), two = Add("two");
        Assert.Equal(0, Run("copy", one.ToString(), two.ToString()).Code);
        Assert.Equal("one\ntwo", _place.Board.Content!.Text!.ReplaceLineEndings("\n"));
        Assert.Equal(0, Run("copy", one.ToString(), "--change", "upper").Code);
        Assert.Equal("ONE", _place.Board.Content!.Text);
        Assert.Equal(0, Run("paste", two.ToString()).Code);
        Assert.Equal("two", _place.Board.Content!.Text);
        Assert.Equal(2, History.Find(two)!.TimesPasted); // copied once, and pasted once
        _place.IsOpen = false;
        Assert.Equal(ExitCode.Failed, Run("paste", two.ToString()).Code);
        Assert.Equal(ExitCode.Failed, Run("paste-plain").Code);
    }

    [Fact]
    public void Settings_are_shown_changed_and_moved()
    {
        Assert.Equal(0, Run("settings", "keep-days", "30").Code);
        Assert.Equal(30, _place.Settings.Current.KeepDays);
        Assert.Equal("30\n", Run("settings", "keep-days").Output);
        Assert.Equal(ExitCode.NotUnderstood, Run("settings", "keep-days", "many").Code);
        Assert.Contains("Did you mean keep-days", Run("settings", "keep-day", "1").Notes);
        Assert.Equal(0, Run("settings", "open-shortcut", "ctrl+shift+v").Code);
        Assert.Equal("Ctrl+Shift+V\n", Run("settings", "open-shortcut").Output);
        Assert.Equal(ExitCode.NotUnderstood, Run("settings", "open-shortcut", "v").Code);
        // Nobody could copy anymore, or one of two would never come.
        Assert.Contains("every app", Run("settings", "open-shortcut", "Ctrl+C").Notes);
        Assert.Contains("already uses Ctrl+Shift+V", Run("settings", "plain-shortcut", "ctrl+shift+v").Notes);
        Assert.Equal("Ctrl+Shift+V\n", Run("settings", "open-shortcut").Output);
        Assert.Equal("none\n", Run("settings", "plain-shortcut").Output);
        Assert.Equal(0, Run("settings", "open-shortcut", "ctrl+shift+v").Code);
        Assert.Contains("settings", _place.Told);
        Run("settings", "export", "mine.json");
        Assert.Equal(ExitCode.NeedsYes, Run("settings", "reset").Code);
        Assert.Equal(0, Run("settings", "reset", "--yes").Code);
        Assert.NotEqual(30, _place.Settings.Current.KeepDays);
        Assert.Contains("30", Run("settings", "import", "mine.json", "--dry-run").Output);
        Assert.NotEqual(30, _place.Settings.Current.KeepDays);
        Assert.Equal(0, Run("settings", "import", "mine.json").Code);
        Assert.Equal(30, _place.Settings.Current.KeepDays);
        Assert.Equal(ExitCode.Failed, Pipe("{}", "settings", "import").Code);

        Run("leave-out", "secret.exe");
        Add("from there", "secret.exe");
        Assert.Contains("secret.exe", Run("leave-out").Output);
        Assert.Equal(ExitCode.NeedsYes, Run("leave-out", "secret.exe", "--delete-copies").Code);
        Run("leave-out", "secret.exe", "--delete-copies", "--yes");
        Assert.Empty(History.Copies);
        Run("leave-out", "SECRET.exe", "--remove");
        Assert.DoesNotContain("secret.exe", Run("leave-out").Output);
        Assert.Equal(ExitCode.Failed, Run("leave-out", "secret.exe", "--remove").Code);
    }

    [Fact]
    public void Every_setting_takes_back_what_it_shows()
    {
        var all = new Settings();
        foreach (var setting in SettingName.All)
        {
            string shown = setting.Get(all);
            Assert.True(setting.Set(all, shown), $"{setting.Name} does not take {shown}");
            Assert.Equal(shown, setting.Get(all));
            Assert.False(setting.Set(new Settings(), "nonsense!"), setting.Name);
        }
    }

    [Fact]
    public void The_app_does_what_it_is_told()
    {
        Run("pause", "15");
        Assert.True(_place.Settings.Current.IsPausedNow && _place.Settings.Current.PausedUntil is not null);
        Assert.Contains("paused until", Run("status").Output);
        Run("resume");
        Assert.False(_place.Settings.Current.IsPausedNow);
        Assert.Equal(ExitCode.NotUnderstood, Run("pause", "soon").Code);
        Run("open");
        Run("show");
        Run("open", "settings");
        Run("open", "snippets");
        Assert.Equal(ExitCode.NotUnderstood, Run("open", "sesame").Code);
        Add("https://example.com/x");
        Run("open-link", "newest");
        Add("just words");
        Assert.Equal(ExitCode.Failed, Run("open-link", "newest").Code);
        Assert.Equal(ExitCode.Failed, Run("open-folder", "newest").Code);
        Run("update");
        _place.Newest = "2.0.0";
        Assert.Contains("2.0.0", Run("update", "--check").Output);
        Assert.DoesNotContain("update", _place.Told);
        Run("update");
        Run("quit");
        Assert.Equal(["show", "show", "settings window", "snippets window", "open https://example.com/x", "update", "quit"], _place.Told);
        Assert.Equal("Better things\n", Run("news").Output);
        Assert.Contains("logs", Run("log").Output);
        _place.IsOpen = false;
        Run("start");
        Assert.Equal("start", _place.Told[^1]);
    }

    [Fact]
    public void Texts_are_changed_and_checked_without_the_app()
    {
        Assert.Equal("HELLO\n", Pipe("hello", "change", "upper").Output);
        Assert.Equal("https://example.com/a?id=1\n", Run("change", "cleanlinks", "https://example.com/a?id=1&utm_source=x").Output);
        Assert.Equal("card number\n", Pipe("4111 1111 1111 1111\n", "check").Output);
        Assert.Equal("no\n", Run("check", "hello").Output);
        Assert.Equal(ExitCode.Failed, Pipe("not json", "change", "json").Code);
        Assert.Equal(ExitCode.NotUnderstood, Run("change", "nonsense", "a").Code);
        Assert.False(CommandLine.NeedsPlace(["change", "upper"]));
        Assert.False(CommandLine.NeedsPlace(["list", "--help"]));
        Assert.True(CommandLine.NeedsPlace(["list"]));
    }

    [Fact]
    public void Mistakes_are_explained()
    {
        var (code, output, notes) = Run("serch", "x");
        Assert.Equal((ExitCode.NotUnderstood, ""), (code, output));
        Assert.Contains("Did you mean search?", notes);
        Assert.Contains("See: oddclipboard --help", notes);
        Assert.Contains("See: oddclipboard list --help", Run("list", "--nonsense").Notes);
        Assert.Equal(ExitCode.NotUnderstood, Run("groups", "Work").Code);
        Assert.Contains("--limit", Run("list", "--limt", "3").Notes);
        Assert.Equal(ExitCode.NotUnderstood, Run("list", "--limit").Code);
        Assert.Equal(ExitCode.NotUnderstood, Run("list", "--json=yes").Code);
        Assert.Equal(ExitCode.NotUnderstood, Run("delete", "--yes").Code);
        // Words that look like options come after two dashes.
        Assert.Equal(0, Run("add", "--", "--json").Code);
        Assert.Equal("--json", Run("get", "newest").Output);
    }

    [Fact]
    public void Codes_in_a_copy_do_not_reach_the_terminal()
    {
        Add("red \u001b[31mtext\u001b]0;title\a");
        Assert.DoesNotContain('\u001b', RunWith(new TestIo(Folder, null) { ShowsOutput = true }, "get", "newest").Output);
        Assert.DoesNotContain('\u001b', RunWith(new TestIo(Folder, null) { ShowsOutput = true }, "list").Output);
        Assert.Contains('\u001b', Run("get", "newest").Output);
    }

    [Fact]
    public void Large_input_goes_through_and_too_large_input_does_not()
    {
        _place.Settings.Change(all => all.LargestMegabytes = 2);
        string text = string.Concat(Enumerable.Repeat("0123456789abcde\n", 100_000)) + "end";
        Assert.Equal(0, Pipe(text, "add").Code);
        Assert.Equal(text, Run("get", "newest").Output);
        Assert.Contains("more than 2 MB", Pipe(text + text, "add").Notes);
    }

    [Fact]
    public void Help_has_examples_for_every_command()
    {
        string all = Run("help").Output;
        Assert.Equal((ExitCode.NotUnderstood, all, ""), Run());
        Assert.Equal((0, all, ""), Run("--help"));
        Assert.Equal("oddclipboard 1.2.3\n", Run("--version").Output);
        Assert.All(all.Split('\n'), line => Assert.True(line.Length <= 80, line));
        foreach (var command in CommandLine.All)
        {
            Assert.Contains("  " + command.Name, all);
            string help = Run("help", command.Name).Output;
            Assert.Equal(help, Run(command.Name, "--help").Output);
            Assert.All(help.Split('\n').TakeWhile(line => line != "Examples:"), line => Assert.True(line.Length <= 80, line));
            Assert.NotEmpty(command.Examples);
            Assert.All(command.FullExamples, example => Assert.Contains(example, help));
            Assert.EndsWith(".", command.About);
            Assert.Equal(command.Options.Length + 2, command.Options.Concat(CommandLine.Everywhere).Select(one => one.Name).Distinct().Count());
            Assert.All(command.Options, option => Assert.False(option.About.EndsWith('.') || char.IsUpper(option.About[0]), option.About));
        }
    }

    /// <summary>What the help shows is what people copy.</summary>
    [Fact]
    public void Every_example_is_understood()
    {
        foreach (var command in CommandLine.All)
            foreach (var example in command.FullExamples)
            {
                string line = example[example.LastIndexOf("oddclipboard ", StringComparison.Ordinal)..].Split(" >")[0];
                var words = Regex.Matches(line, "\"([^\"]*)\"|(\\S+)").Select(word => word.Groups[1].Success ? word.Groups[1].Value : word.Value).Skip(1).ToArray();
                var (code, _, notes) = Pipe(example.Contains("my-password", StringComparison.Ordinal) ? "my-password" : "{}", words);
                Assert.True(code != ExitCode.NotUnderstood, $"{example}: {notes}");
            }
    }

    [Theory]
    [InlineData("powershell")]
    [InlineData("bash")]
    [InlineData("zsh")]
    [InlineData("fish")]
    public void Completions_know_every_command(string shell)
    {
        string text = Run("completions", shell).Output;
        foreach (var command in CommandLine.All)
            Assert.Contains(command.Name, text);
        Assert.Contains("keep-days", text);
        Assert.DoesNotContain("\r", text);
        if (Environment.GetEnvironmentVariable("ODDCLIPBOARD_TEST_PICTURES") is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "completions." + shell), text);
        }
    }

    [Fact]
    public void A_command_can_be_pasted_into_a_shell()
    {
        Assert.Equal("oddclipboard paste 42", CommandLine.Quote("paste", "42"));
        Assert.Equal(OperatingSystem.IsWindows() ? "oddclipboard paste 'It''s $HOME'" : "oddclipboard paste 'It'\\''s $HOME'", CommandLine.Quote("paste", "It's $HOME"));
    }

    // Nothing in the window without a command

    [Fact]
    public void Snippets_ask_for_what_is_missing_and_have_a_shortcut()
    {
        Assert.Equal(ExitCode.Done, Run("snippet", "Reply", "Dear {ask:Name}, {ask:End=bye}", "--keys", "Ctrl+Alt+R").Code);
        var entry = History.Entries[0];
        Assert.Equal((3u, (uint)'R'), (entry.KeyModifiers, entry.Key));
        var (code, _, notes) = Run("copy", "Reply");
        Assert.Equal(ExitCode.NotUnderstood, code);
        Assert.Contains("--fill Name=...", notes);
        Assert.Equal(ExitCode.Done, Run("copy", "Reply", "--fill", "name=Anna").Code);
        Assert.Equal("Dear Anna, bye", _place.Board.Content!.Text);
        Assert.Equal(ExitCode.Done, Run("copy", "Reply", "--fill", "Name=A=B", "--fill", "End=so long").Code);
        Assert.Equal("Dear A=B, so long", _place.Board.Content.Text);
        Assert.Equal(ExitCode.NotUnderstood, Run("copy", "Reply", "--fill", "Name=A", "--fill", "Nme=B").Code);
        Assert.Equal(ExitCode.Done, Run("edit", "Reply", "--keys", "none").Code);
        Assert.Equal(0u, entry.Key);
        Assert.Equal(ExitCode.NotUnderstood, Run("edit", Add("text").ToString(), "--keys", "Ctrl+Alt+R").Code);
    }

    [Fact]
    public void Several_are_joined_or_pasted_in_turn()
    {
        long a = Add("a"), b = Add("b");
        Run("copy", $"{a}", $"{b}", "--join", "comma");
        Assert.Equal("a, b", _place.Board.Content!.Text);
        Run("settings", "join-with", "nothing");
        Run("copy", $"{a}", $"{b}");
        Assert.Equal("ab", _place.Board.Content.Text);
        Assert.Equal(ExitCode.NotUnderstood, Run("copy", $"{a}", $"{b}", "--join", "glue").Code);
        Assert.Equal(ExitCode.Done, Run("paste", $"{b}", $"{a}", "--in-turn").Code);
        Assert.Contains($"in turn {b} {a}", _place.Told);
    }

    [Fact]
    public void Rules_are_added_tried_and_removed()
    {
        Assert.Equal(ExitCode.NotUnderstood, Run("rules", "add", "secret").Code);
        Assert.Equal(ExitCode.NotUnderstood, Run("rules", "add", "(", "--pattern", "--skip").Code);
        Assert.Equal(ExitCode.Done, Run("rules", "add", @"order (\d+)", "--pattern", "--replace", "#$1").Code);
        Assert.Equal(ExitCode.Done, Run("rules", "add", "internal", "--app", "word", "--skip").Code);
        Assert.Equal("#42", Run("rules", "try", "order 42").Output.Trim());
        Assert.Equal("It isn't kept.", Run("rules", "try", "internal memo", "--app", "WINWORD.EXE").Output.Trim());
        Assert.Contains("\"does\":\"skip\"", Run("rules", "--json").Output);
        Run("rules", "off", "1");
        Assert.Equal("order 42", Run("rules", "try", "order 42").Output.Trim());
        Assert.Equal(ExitCode.Done, Run("rules", "remove", "1").Code);
        Assert.Equal(ExitCode.Failed, Run("rules", "remove", "2").Code);
        Assert.Single(_place.Settings.Current.Rules);
    }

    [Fact]
    public void Sharing_is_turned_on_with_a_piped_password()
    {
        Assert.Equal(ExitCode.NotUnderstood, Run("sync", "on", "shared folder").Code);
        Assert.Equal(ExitCode.Failed, Pipe("long enough\r\n", "sync", "on", "shared folder").Code);
        Directory.CreateDirectory(Path.Combine(Folder, "shared folder"));
        Assert.Equal(ExitCode.Failed, Pipe("short\n", "sync", "on", "shared folder").Code);
        Assert.Equal(ExitCode.Done, Pipe("long enough\r\n", "sync", "on", "shared folder").Code);
        Assert.Contains("shared folder", Run("sync").Output);
        Assert.Equal(ExitCode.Done, Run("sync", "now").Code);
        Assert.Equal(ExitCode.Done, Run("sync", "off").Code);
        Assert.Equal(ExitCode.Failed, Run("sync", "now").Code);
        _place.Sync!.Dispose();
    }

    [Fact]
    public void Regular_expressions_find_copies()
    {
        Add("INV-2041 from March");
        Add("INV-abc");
        Assert.Contains("2041", Run("search", "--pattern", @"inv-\d+").Output);
        Assert.DoesNotContain("abc", Run("search", @"/inv-\d+/").Output);
        Assert.Equal(ExitCode.NotUnderstood, Run("search", "--pattern", "(").Code);
        Assert.Equal(ExitCode.Failed, Run("search", "inv", "--app", "word").Code);
        Assert.NotEqual("", Run("list", "--days", "1").Output);
        Assert.Contains("2041", Run("search", "inv", "--days", "1").Output);
    }

    [Fact]
    public void The_history_goes_into_a_file_and_comes_back()
    {
        long pinned = Add("keep me");
        Add("and me");
        History.SetPinned(pinned, true);
        Assert.Equal(ExitCode.NotUnderstood, Run("export", "all.oddclipboard").Code);
        Assert.Equal(ExitCode.NotUnderstood, Pipe("short\n", "export", "all.oddclipboard").Code);
        Assert.Equal(ExitCode.Done, Pipe("long enough\n", "export", "all.oddclipboard").Code);
        Assert.Equal(-1, File.ReadAllBytes(Path.Combine(Folder, "all.oddclipboard")).AsSpan().IndexOf("keep me"u8));
        Run("clear", "--yes", "--pinned");
        Assert.Empty(History.Entries);
        Assert.Equal(ExitCode.Failed, Pipe("wrong password\n", "import", "all.oddclipboard").Code);
        Assert.Equal(ExitCode.Done, Pipe("long enough\n", "import", "all.oddclipboard").Code);
        Assert.Equal(ExitCode.Done, Pipe("long enough\n", "import", "all.oddclipboard").Code);
        Assert.Equal(["and me", "keep me"], History.Entries.Select(entry => entry.Text));
        Assert.True(History.Entries[1].IsPinned);
    }

    [Fact]
    public void A_backup_that_was_cut_off_says_so()
    {
        Add("one");
        Add("two");
        Pipe("long enough\n", "export", "all.oddclipboard");
        string path = Path.Combine(Folder, "all.oddclipboard");
        File.WriteAllBytes(path, File.ReadAllBytes(path)[..^40]);
        var (code, _, notes) = Pipe("long enough\n", "import", "all.oddclipboard");
        Assert.Equal(ExitCode.Failed, code);
        Assert.Contains("damaged", notes);
        File.WriteAllText(path, "something else");
        Assert.Contains("no history", Pipe("long enough\n", "import", "all.oddclipboard").Notes);
    }

    [Fact]
    public void The_copy_before_the_last_is_pasted_and_then_older_ones()
    {
        Add("oldest");
        Add("middle");
        Add("newest");
        foreach (string expected in (string[])["middle", "oldest"])
        {
            Assert.Equal(ExitCode.Done, Run("paste-previous").Code);
            Assert.Equal(expected, _place.Board.Content!.Text);
        }

        Assert.Equal(ExitCode.Failed, Run("paste-previous").Code);
    }

    [Fact]
    public void Pinned_ones_are_moved_and_the_last_minutes_are_deleted()
    {
        long a = Add("a"), b = Add("b"), c = Add("c");
        foreach (long id in (long[])[a, b, c])
            History.SetPinned(id, true);
        Assert.Equal([c, b, a], OddClipboard.History.InOrder(History.Entries).Select(entry => entry.Id));
        Run("pin", $"{a}", "--first");
        Assert.Equal([a, c, b], OddClipboard.History.InOrder(History.Entries).Select(entry => entry.Id));
        Add("just now");
        long old = Add("long ago");
        History.Find(old)!.Added = DateTime.UtcNow.AddHours(-2);
        Assert.Equal(ExitCode.Done, Run("clear", "--last", "15", "--yes").Code);
        Assert.Equal(["a", "b", "c", "long ago"], History.Entries.Select(entry => entry.Text).Order());
    }

    [Fact]
    public void A_text_can_be_typed_instead_of_pasted()
    {
        long id = Add("Pa55 word");
        Assert.Equal(ExitCode.Done, Run("paste", $"{id}", "--type").Code);
        Assert.Equal("Pa55 word", _place.Keys.Typed);
        Assert.Equal(0, _place.Keys.Pastes);
    }

    private static readonly string Root = FindRoot();

    private static string FindRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
            if (File.Exists(Path.Combine(folder.FullName, "docs", "FEATURES.md")))
                return folder.FullName;
        throw new DirectoryNotFoundException("docs/FEATURES.md");
    }

    private static List<(string Feature, string Command)> Table() =>
        [.. File.ReadAllLines(Path.Combine(Root, "docs", "FEATURES.md")).Select(line => Regex.Match(line, @"^\| (.+?) \| (.+?) \|$")).Where(match => match.Success).Select(match => (match.Groups[1].Value.Trim(), match.Groups[2].Value.Trim()))];

    [Fact]
    public void Every_feature_in_the_windows_has_a_command()
    {
        var table = Table();
        var titles = Directory.GetFiles(Path.Combine(Root, "src", "OddClipboard", "UI"), "*.cs").SelectMany(file => Regex.Matches(File.ReadAllText(file),
            "(?:Card|Link)\\(\"[^\"]*\", \"([^\"]+)\"|Parts\\.Item\\(\"([^\"]+)\"|menu\\.Add\\(Parts\\.T\\(\"([^\"]+)\"").Select(match => match.Groups.Values.Skip(1).First(group => group.Success).Value.Trim())).Distinct().ToArray();
        Assert.True(titles.Length > 50, "The titles were not found.");
        var missing = titles.Where(title => !table.Exists(row => row.Feature == title)).ToArray();
        Assert.True(missing.Length == 0, "Not in docs/FEATURES.md: " + string.Join(", ", missing));
    }

    [Fact]
    public void Every_command_in_the_table_exists_and_every_command_is_in_it()
    {
        var used = new HashSet<string>();
        foreach (var (feature, row) in Table())
            foreach (Match match in Regex.Matches(row, "`oddclipboard ([^`]+)`"))
            {
                var words = match.Groups[1].Value.Split(' ');
                var command = CommandLine.Find(words[0]);
                Assert.True(command is not null, $"{feature}: there is no command {words[0]}");
                used.Add(words[0]);
                if (words[0] == "settings" && words.Length > 1 && words[1] is not ("export" or "import" or "reset"))
                {
                    Assert.True(SettingName.All.Any(one => one.Name == words[1]), $"{feature}: there is no setting {words[1]}");
                    used.Add("settings " + words[1]);
                }

                foreach (var option in words.Skip(1).Where(word => word.StartsWith("--", StringComparison.Ordinal)))
                    Assert.True(command.Options.Concat(CommandLine.Everywhere).Any(one => "--" + one.Name == option), $"{feature}: {words[0]} has no {option}");
            }

        var missing = CommandLine.All.Select(one => one.Name).Concat(SettingName.All.Select(one => "settings " + one.Name)).Where(name => !used.Contains(name)).ToArray();
        Assert.True(missing.Length == 0, "Not in docs/FEATURES.md: " + string.Join(", ", missing));
    }

    /// <summary>After changing a command, run this once with UPDATE_COMMANDS=1.</summary>
    [Fact]
    public void The_page_of_commands_is_up_to_date()
    {
        string file = Path.Combine(Root, "docs", "COMMANDS.md");
        if (Environment.GetEnvironmentVariable("UPDATE_COMMANDS") == "1")
            File.WriteAllText(file, CommandLine.Markdown());
        Assert.Equal(CommandLine.Markdown(), File.ReadAllText(file).ReplaceLineEndings("\n"));
    }

    [Fact]
    public void Every_setting_has_a_name()
    {
        string[] elsewhere = [nameof(Settings.OpenModifiers), nameof(Settings.PlainModifiers), nameof(Settings.PreviousModifiers), nameof(Settings.IsSetUp), nameof(Settings.LastVersion), nameof(Settings.PastePermission), nameof(Settings.ToldProblem),
            nameof(Settings.IsPaused), nameof(Settings.PausedUntil), nameof(Settings.LeftOutApps), nameof(Settings.Rules), nameof(Settings.SyncFolder)];
        var saved = typeof(Settings).GetProperties().Where(one => one.CanWrite).Select(one => one.Name).Except(elsewhere);
        Assert.Equal(saved.Order(), SettingName.All.Select(one => one.Property).Order());
    }

    [Theory]
    [InlineData("file:///C:/Windows/notepad.exe")]
    [InlineData("file://server/share/tool.exe")]
    [InlineData("ms-settings://about")]
    public void Only_links_to_the_web_are_opened(string link)
    {
        Add(link);
        Assert.Equal(ExitCode.Failed, Run("open-link", "newest").Code);
        Assert.DoesNotContain(_place.Told, told => told.StartsWith("open", StringComparison.Ordinal));
        Add("www.example.com/a");
        Assert.Equal(ExitCode.Done, Run("open-link", "newest").Code);
        Assert.Contains("open https://www.example.com/a", _place.Told);
    }

    [Fact]
    public void What_was_not_saved_is_not_reported_as_done()
    {
        long id = Add("one");
        _place.IsDiskFull = true;
        foreach (var command in new[] { "add two", $"pin {id}", $"edit {id} three", "snippet Mail regards", $"group Work {id}" })
        {
            var (code, output, notes) = Run(command.Split(' '));
            Assert.Equal((ExitCode.Failed, ""), (code, output));
            Assert.Contains("disk is full", notes);
        }
    }

    [Fact]
    public void A_file_that_cannot_be_read_is_said_and_codes_do_not_reach_the_terminal()
    {
        Directory.CreateDirectory(Path.Combine(Folder, "a.png"));
        var (code, _, notes) = Run("add", "--picture", "a.png");
        Assert.Equal(ExitCode.Failed, code);
        Assert.StartsWith("oddclipboard: ", notes);
        History.Add(ClipContent.FromFiles([Path.Combine(Folder, "gone\u001b]0;owned\u0007", "b.txt")]), "x");
        notes = Run("open-folder", "newest").Notes;
        Assert.Contains("owned", notes);
        Assert.DoesNotContain('\u001b', notes);
    }

    [Theory]
    [InlineData("Mail", true)]
    [InlineData("42", false)]
    [InlineData("-5", false)]
    [InlineData("Newest", false)]
    [InlineData("-sig", false)]
    public void A_name_that_means_something_else_is_not_used_as_one(string title, bool isUsed)
    {
        var entry = History.AddSnippet(title, "regards");
        Assert.Equal(isUsed ? title : entry.Id.ToString(), Call.NameOf(entry));
        Assert.Equal("regards", Run("get", Call.NameOf(entry)).Output);
    }
}
