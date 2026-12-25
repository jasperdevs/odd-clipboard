using System.Globalization;
using System.Text;
using System.Text.Json;
using OddClipboard.Platform;

namespace OddClipboard.Commands;

public static partial class CommandLine
{
    private const string Name = "oddclipboard";

    /// <summary>Nobody can type this one, so it separates what an option was given several times.</summary>
    internal const char BetweenRepeated = '\0';

    /// <summary>Whether the app or its history is needed, and not only what is typed or piped in.</summary>
    public static bool NeedsPlace(IReadOnlyList<string> arguments) =>
        arguments.Count > 0 && !arguments.Any(word => word is "--help" or "-h" or "--version") && Find(arguments[0]) is { IsAlone: false };

    public static int Run(IReadOnlyList<string> arguments, ICommandIo io, ICommandPlace place)
    {
        try
        {
            return Read(arguments, io, place) is { } call ? call.Command.Run(call) : arguments.Count == 0 ? ExitCode.NotUnderstood : ExitCode.Done;
        }
        catch (Exception ex) when (ex is IOException and not TerminalGoneException or UnauthorizedAccessException)
        {
            // A file that is gone, locked, or not for this user.
            io.Note($"{Name}: {Call.ForTerminal(ex.Message)}");
            return ExitCode.Failed;
        }
        catch (CommandProblem problem)
        {
            io.Note($"{Name}: {Call.ForTerminal(problem.Message)}");
            if (problem.Code == ExitCode.NotUnderstood)
                io.Note($"See: {Name}{(arguments.Count > 0 && Find(arguments[0].ToLowerInvariant()) is { } command && command.Name != "help" ? " " + command.Name : "")} --help");
            return problem.Code;
        }
        catch (OperationCanceledException)
        {
            return ExitCode.Stopped;
        }
    }

    /// <summary>Null when the help or the version was all that was wanted.</summary>
    private static Call? Read(IReadOnlyList<string> arguments, ICommandIo io, ICommandPlace place)
    {
        if (arguments.Count == 0 || arguments[0] is "--help" or "-h" or "--version")
        {
            io.Write(Encoding.UTF8.GetBytes((arguments.Count > 0 && arguments[0] == "--version" ? $"{Name} {place.Version}" : HelpText(null)) + "\n"));
            return null;
        }

        string wanted = arguments[0].ToLowerInvariant();
        if (Find(wanted) is not { } command)
            throw new CommandProblem($"There is no command \"{arguments[0]}\".{Near(wanted, All.Select(one => one.Name), "")}", ExitCode.NotUnderstood);
        var words = new List<string>();
        var options = new Dictionary<string, string>();
        bool onlyWords = false;
        for (int i = 1; i < arguments.Count; i++)
        {
            string word = arguments[i];
            // Secrets have numbers below zero.
            if (onlyWords || word.Length < 2 || word[0] != '-' || char.IsAsciiDigit(word[1]))
            {
                words.Add(word);
                continue;
            }

            if (word == "--")
            {
                onlyWords = true;
                continue;
            }

            string name = word, value = "";
            int equals = word.StartsWith("--", StringComparison.Ordinal) ? word.IndexOf('=') : -1;
            if (equals > 0)
                (name, value) = (word[..equals], word[(equals + 1)..]);
            var known = command.Options.Concat(Everywhere).ToArray();
            var option = known.FirstOrDefault(one => "--" + one.Name == name || one.Short is { } letter && name.Length == 2 && name[1] == letter)
                ?? throw new CommandProblem($"There is no option {name}.{Near(name.TrimStart('-'), known.Select(one => one.Name), "--")}", ExitCode.NotUnderstood);
            if (option.Value is null && equals > 0)
                throw new CommandProblem($"--{option.Name} takes no value.", ExitCode.NotUnderstood);
            if (option.Value is not null && equals < 0)
                value = ++i < arguments.Count ? arguments[i] : throw new CommandProblem($"--{option.Name} needs something after it: {option.Text}.", ExitCode.NotUnderstood);
            if (option.Value is not null && options.TryGetValue(option.Name, out var before))
                value = option.CanRepeat ? before + BetweenRepeated + value : throw new CommandProblem($"--{option.Name} is there twice.", ExitCode.NotUnderstood);
            options[option.Name] = value;
        }

        if (options.ContainsKey("help"))
        {
            io.Write(Encoding.UTF8.GetBytes(HelpText(command) + "\n"));
            return null;
        }

        if (options.ContainsKey("version"))
        {
            io.Write(Encoding.UTF8.GetBytes($"{Name} {place.Version}\n"));
            return null;
        }

        int most = command.Words.Length == 0 ? 0 : command.Words.Contains("...", StringComparison.Ordinal) ? int.MaxValue : command.Words.Split(' ').Length;
        if (command.Name is "settings" or "sync")
            most = int.MaxValue; // a shortcut or a path may have spaces in it
        if (words.Count > most)
            throw new CommandProblem($"\"{words[most]}\" is too much.", ExitCode.NotUnderstood);
        return new Call(command, words, options, io, place);
    }

    private static string Near(string typed, IEnumerable<string> names, string before) =>
        names.FirstOrDefault(name => Distance(typed, name) <= (name.Length < 5 ? 1 : 2) || typed.Length > 2 && name.StartsWith(typed, StringComparison.Ordinal)) is { } near ? $" Did you mean {before}{near}?" : "";

    private static int Distance(string a, string b)
    {
        var row = Enumerable.Range(0, b.Length + 1).ToArray();
        for (int i = 1; i <= a.Length; i++)
        {
            int before = row[0]++;
            for (int j = 1; j <= b.Length; j++)
                (before, row[j]) = (row[j], Math.Min(Math.Min(row[j], row[j - 1]) + 1, before + (a[i - 1] == b[j - 1] ? 0 : 1)));
        }

        return row[^1];
    }

    /// <summary>For "Copy as command": a line that can be pasted into PowerShell on Windows, and into bash, zsh, and fish elsewhere.</summary>
    public static string Quote(params string[] words) => Name + " " + string.Join(' ', words.Select(word =>
        word.Length > 0 && word.All(letter => char.IsLetterOrDigit(letter) || letter is '.' or '/' or ':' or '=' or '+' or '-' or '_') ? word
        : OperatingSystem.IsWindows() ? "'" + string.Concat(word.Select(letter => letter is '\'' or '‘' or '’' or '‚' or '‛' ? $"{letter}{letter}" : letter.ToString())) + "'"
        : "'" + word.Replace("'", "'\\''") + "'"));

    // Help

    private const string Codes = "Ends with 0 when it is done, 1 when something did not work or was not found, 2 when the command is wrong, 3 when nobody said yes, and 130 when it was stopped.";

    private static int Help(Call call)
    {
        call.Io.Write(Encoding.UTF8.GetBytes(HelpText(call.Words.Count == 0 ? null : Find(call.Words[0].ToLowerInvariant())
            ?? throw new CommandProblem($"There is no command \"{call.Words[0]}\".{Near(call.Words[0].ToLowerInvariant(), All.Select(one => one.Name), "")}", ExitCode.NotUnderstood)) + "\n"));
        return ExitCode.Done;
    }

    /// <summary>In 80 columns, for all commands or for one.</summary>
    internal static string HelpText(Command? command)
    {
        var text = new StringBuilder();
        if (command is null)
        {
            text.Append($"{Name} keeps everything you copy, and finds it again.\n\n");
            Table(text, All.Select(one => ($"{one.Name} {one.Words}".TrimEnd(), one.About)));
            text.Append("\nExamples:\n");
            foreach (var example in All.Take(4).Select(one => one.FullExamples.First()).Append("git log -1 | oddclipboard add --copy"))
                text.Append($"  {example}\n");
            text.Append('\n').Append(Wrap("A COPY is a number from the list, newest, or the name of a snippet. A text can come through a pipe.", 0)).Append("\n\n");
            text.Append(Wrap(Codes, 0)).Append($"\n\n{Name} help COMMAND shows the options of a command.");
            return text.ToString();
        }

        text.Append($"{Name} {command.Name} {command.Words}".TrimEnd()).Append("\n\n").Append(Wrap(command.About, 0)).Append("\n\n");
        Table(text, command.Options.Append(Everywhere[0]).Select(option => (option.Text, option.About)));
        foreach (var (title, rows) in Lists(command))
        {
            text.Append($"\n{title}\n");
            Table(text, rows);
        }

        text.Append("\nExamples:");
        foreach (var example in command.FullExamples)
            text.Append("\n  " + example);
        return text.ToString();
    }

    /// <summary>What else belongs to a command: the names of settings and changes.</summary>
    private static IEnumerable<(string Title, IEnumerable<(string, string)> Rows)> Lists(Command command) => command.Name switch
    {
        "settings" => [("Settings:", SettingName.All.Select(one => (one.Name, $"{one.About}: {one.Values}")))],
        "change" => [("Changes:", Transforms.All.Select(one => (one.Id, one.Name)))],
        _ => []
    };

    private static void Table(StringBuilder to, IEnumerable<(string Left, string Right)> rows)
    {
        var all = rows.ToArray();
        int left = Math.Min(all.Max(row => row.Left.Length), 26) + 4;
        foreach (var (name, about) in all)
            to.Append(("  " + name).PadRight(left)).Append(name.Length + 4 > left ? "\n" + new string(' ', left) : "").Append(Wrap(about, left)).Append('\n');
    }

    private static string Wrap(string text, int indent)
    {
        var to = new StringBuilder();
        int column = indent;
        foreach (var word in text.Split(' '))
        {
            if (column > indent && column + 1 + word.Length >= 80)
            {
                to.Append('\n').Append(' ', indent);
                column = indent;
            }
            else if (column > indent)
            {
                to.Append(' ');
                column++;
            }

            to.Append(word);
            column += word.Length;
        }

        return to.ToString();
    }

    /// <summary>All commands as docs/COMMANDS.md. A test compares the file with this, so that it is never old.</summary>
    public static string Markdown()
    {
        static string Cell(string text) => text.Replace("|", "\\|");
        var text = new StringBuilder($"# OddClipboard in the terminal\n\nMade from the commands themselves. Don't edit it by hand. [FEATURES.md](FEATURES.md) has every feature of the window with its command.\n\n| Command | |\n|---|---|\n");
        foreach (var command in All)
            text.Append($"| [`{command.Name}`](#{command.Name}) | {Cell(command.About)} |\n");
        text.Append($"\nA COPY is a number from the list, `newest`, or the name of a snippet. A text can come through a pipe, also with `-` in its place.\n\n{Codes}\n");
        text.Append("""

            What looks like a password, a key, or a card number is shown as `[hidden]`, and its number starts with a minus. `--secrets` shows the text.

            ## JSON

            `--json` writes one object on each line. A field may be added later, but none is renamed or removed.

            `list`, `search`, `snippets`, and `get` write one line for each copy:

            | Field | |
            |---|---|
            | `id` | The number of the copy |
            | `kind` | `text`, `link`, `color`, `picture`, or `file` |
            | `title` | The name of a snippet, or null |
            | `text` | The text, or the files, one on each line. In a list at most 8192 letters, and null for a picture or a hidden copy |
            | `app` | The app it comes from, or null |
            | `page` | What a link was called where it was copied, or null |
            | `keys` | The shortcut of a snippet, or null |
            | `copied` | When it was copied, such as `2026-01-31T18:04:05Z` |
            | `pinned`, `snippet`, `formatted` | `true` or `false` |
            | `secret` | `true` when it looks like a password, a key, or a card number |
            | `group` | The name of its group, or null |
            | `bytes` | Its size |
            | `width`, `height`, `words` | Only for a picture: its size in pixels, and the words in it |

            Commands that change copies write `{"id":42}` for each of them. `groups` writes `name` and `copies`, `settings` writes `name` and `value`, `leave-out` writes `app`, `change` writes `text`, `check` writes `secret` and `kind`, `update` writes `version`, `newest`, and `update`. `rules` writes `number`, `on`, `find`, `pattern`, `app`, `does`, and `with`, `rules try` writes `kept`, `text`, and `group`, `export` writes `file` and `copies`, and `sync` writes `on`, `folder`, `done`, and `problem`. `status` writes `version`, `running`, `paused`, `pausedUntil`, `copies`, `pinned`, `snippets`, `bytes`, `encrypted`, `folder`, and `problem`. `news` writes `text`, and `log` writes `folder`.

            """.ReplaceLineEndings("\n"));
        foreach (var command in All)
        {
            text.Append($"\n## {command.Name}\n\n{command.About}\n\n```\n{$"{Name} {command.Name} {command.Words}".TrimEnd()}\n```\n\n| Option | |\n|---|---|\n");
            foreach (var option in command.Options.Append(Everywhere[0]))
                text.Append($"| `{Cell(option.Text)}` | {Cell(option.About)} |\n");
            foreach (var (title, rows) in Lists(command))
            {
                text.Append($"\n| {title.TrimEnd(':')} | |\n|---|---|\n");
                foreach (var (name, about) in rows)
                    text.Append($"| `{name}` | {Cell(about)} |\n");
            }

            text.Append("\n```\n").AppendJoin('\n', command.FullExamples).Append("\n```\n");
        }

        return text.ToString();
    }

    // Looking

    private static bool IsKind(ClipEntry entry, string kind) => kind.ToLowerInvariant().TrimEnd('s') switch
    {
        "text" => entry.Kind == ClipKind.Text,
        "link" => entry.Kind == ClipKind.Link,
        "color" => entry.Kind == ClipKind.Color,
        "picture" or "image" => entry.Kind == ClipKind.Image,
        "file" => entry.Kind == ClipKind.Files,
        "pinned" => entry.IsPinned,
        "snippet" => entry.IsSnippet,
        _ => throw new CommandProblem($"There is no kind \"{kind}\". There are: text, link, color, picture, file, pinned, snippet", ExitCode.NotUnderstood)
    };

    private static string KindOf(ClipEntry entry) => entry.Kind switch { ClipKind.Link => "link", ClipKind.Color => "color", ClipKind.Image => "picture", ClipKind.Files => "file", _ => "text" };

    private static int List(Call call)
    {
        int count = call.Number("limit") ?? 20;
        if (call.Words.Count > 0 && !(int.TryParse(call.Words[0], NumberStyles.None, CultureInfo.InvariantCulture, out count) && count > 0))
            throw new CommandProblem($"How many? \"{call.Words[0]}\" can't be it. It has to be a number from 1 on.", ExitCode.NotUnderstood);
        bool snippets = call.Option("kind") is not null || call.Option("group") is not null;
        return Print(call, call.Place.History(false).Entries.Where(entry => snippets || !entry.IsSnippet).Where(Asked(call)).Take(count));
    }

    /// <summary>The filters of the window: kind, group, app, and days.</summary>
    private static Func<ClipEntry, bool> Asked(Call call)
    {
        string? kind = call.Option("kind"), group = call.Option("group"), app = call.Option("app");
        var first = call.Number("days") is { } days ? DateTime.Now.Date.AddDays(1 - days) : DateTime.MinValue;
        return entry => (kind is null || IsKind(entry, kind))
            && (group is null || string.Equals(entry.Group, group, StringComparison.CurrentCultureIgnoreCase))
            && (app is null || entry.SourceApp?.Contains(app, StringComparison.OrdinalIgnoreCase) == true)
            && (first == DateTime.MinValue || !entry.IsSnippet && entry.Copied.ToLocalTime() >= first);
    }

    private static int Snippets(Call call) => Print(call, call.Place.History(false).Entries.Where(entry => entry.IsSnippet).OrderBy(entry => entry.Title ?? entry.Line, StringComparer.CurrentCultureIgnoreCase));

    private static int Search(Call call)
    {
        if (call.Words.Count == 0)
            throw new CommandProblem($"What for?", ExitCode.NotUnderstood);
        string words = string.Join(' ', call.Words);
        if (call.Has("pattern"))
            words = Searcher.PatternOf($"/{words}/") is null ? throw new CommandProblem($"\"{words}\" is no regular expression.", ExitCode.NotUnderstood) : $"/{words}/";
        var history = call.Place.History(false);
        var found = Searcher.Find(history.Entries, words, history).Select(hit => hit.Entry).Where(Asked(call)).Take(call.Number("limit") ?? 50).ToArray();
        Print(call, found);
        if (found.Length > 0)
            return ExitCode.Done;
        call.Note("No copies match your search.");
        return ExitCode.Failed;
    }

    private static int Print(Call call, IEnumerable<ClipEntry> entries)
    {
        if (call.IsJson)
        {
            foreach (var entry in entries)
                call.Json(json => Write(json, entry, call.Has("secrets")));
            return ExitCode.Done;
        }

        foreach (var entry in entries)
            call.Line(Shown(call, entry));
        return ExitCode.Done;
    }

    private static string Shown(Call call, ClipEntry entry)
    {
        string what = entry.IsSensitive && !call.Has("secrets") ? "[hidden]"
            : entry.Kind == ClipKind.Image ? $"[{entry.Width} × {entry.Height}] {TextRules.OneLine(entry.PictureText ?? "", 80)}"
            : entry.IsSnippet && entry.Title is not null ? $"{entry.Title}: {TextRules.OneLine(entry.Text, 80)}" : entry.Kind == ClipKind.Files && !entry.Text.Contains('\n') ? entry.Text : TextRules.OneLine(entry.Line, 100);
        return Call.ForTerminal($"{entry.Id,6}  {entry.Copied.ToLocalTime():yyyy-MM-dd HH:mm}  {(entry.IsPinned ? "*" : " ")} {what}".TrimEnd());
    }

    private static void Write(Utf8JsonWriter json, ClipEntry entry, bool secrets, string? whole = null)
    {
        bool hidden = entry.IsSensitive && !secrets;
        json.WriteStartObject();
        json.WriteNumber("id", entry.Id);
        json.WriteString("kind", KindOf(entry));
        json.WriteString("title", entry.Title);
        json.WriteString("text", hidden || entry.Kind == ClipKind.Image ? null : whole ?? entry.Text);
        json.WriteString("app", entry.SourceApp);
        json.WriteString("page", entry.PageTitle);
        json.WriteString("keys", entry.Key == 0 ? null : KeyNames.Format(entry.KeyModifiers, entry.Key));
        json.WriteString("copied", entry.Copied.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture));
        json.WriteBoolean("pinned", entry.IsPinned);
        json.WriteString("group", entry.Group);
        json.WriteBoolean("snippet", entry.IsSnippet);
        json.WriteBoolean("secret", entry.IsSensitive);
        json.WriteBoolean("formatted", entry.IsFormatted);
        json.WriteNumber("bytes", entry.Size);
        if (entry.Kind == ClipKind.Image)
        {
            json.WriteNumber("width", entry.Width);
            json.WriteNumber("height", entry.Height);
            json.WriteString("words", entry.PictureText);
        }

        json.WriteEndObject();
    }

    private static int Groups(Call call)
    {
        var history = call.Place.History(false);
        var groups = history.Groups.Select(name => (Name: name, Count: history.Entries.Count(entry => string.Equals(entry.Group, name, StringComparison.CurrentCultureIgnoreCase)))).ToArray();
        if (call.IsJson)
            foreach (var (name, count) in groups)
                call.Json(json =>
                {
                    json.WriteStartObject();
                    json.WriteString("name", name);
                    json.WriteNumber("copies", count);
                    json.WriteEndObject();
                });
        else
            foreach (var (name, count) in groups)
                call.Line($"{count,6}  {name}");
        return ExitCode.Done;
    }

    private static int Get(Call call)
    {
        var history = call.Place.History(false);
        var entries = call.Copies(history);
        if (entries.FirstOrDefault(entry => entry.IsSensitive && !call.Has("secrets")) is { } secret)
            throw new CommandProblem($"{secret.Id} looks like a password, a key, or a card number. Say --secrets to see it.", ExitCode.NeedsYes);
        ClipContent Load(ClipEntry entry) => history.Load(entry.Id) ?? throw new CommandProblem($"{entry.Id} can't be read.");
        string? file = call.Option("output") is { } name and not "-" ? name : null;

        if (call.IsJson)
        {
            foreach (var entry in entries)
                call.Json(json => Write(json, entry, true, entry.Kind == ClipKind.Image ? null : call.Changed(Load(entry).AsPlainText().Text ?? "")));
            return ExitCode.Done;
        }

        byte[] result;
        if (entries is [{ Kind: ClipKind.Image } picture] && !call.Has("words"))
        {
            result = Load(picture).Get(ClipFormats.Png) ?? throw new CommandProblem($"{picture.Id} can't be read.");
            if (file is null && call.Io.ShowsOutput)
                throw new CommandProblem($"This is a picture, {picture.Width} × {picture.Height}. Save it with: {Name} get {picture.Id} -o picture.png", ExitCode.NotUnderstood);
        }
        else
        {
            var parts = entries.Select(entry =>
                call.Has("words") ? entry.PictureText ?? (entry.Kind == ClipKind.Image ? "" : throw new CommandProblem($"{entry.Id} is no picture.", ExitCode.NotUnderstood))
                : entry.Kind == ClipKind.Image ? throw new CommandProblem($"{entry.Id} is a picture. Get it alone, with -o.", ExitCode.NotUnderstood)
                : call.Has("html") ? Load(entry).Html ?? throw new CommandProblem($"{entry.Id} has no formatted text.")
                : call.Changed(Load(entry).AsPlainText().Text ?? ""));
            string text = string.Join("\n", parts);
            result = Encoding.UTF8.GetBytes(call.Io.ShowsOutput && file is null ? Call.ForTerminal(text) + (text.EndsWith('\n') ? "" : "\n") : text);
        }

        if (file is null)
        {
            call.Io.Write(result);
            return ExitCode.Done;
        }

        call.WriteFile(file, result);
        call.Line(call.FullPath(file));
        return ExitCode.Done;
    }

    // Pasting

    private static int Copy(Call call)
    {
        var clipboard = call.Place.Clipboard ?? throw new CommandProblem($"This system only keeps the clipboard while OddClipboard runs. Start it with: {Name} start", ExitCode.Failed);
        var history = call.Place.History(false);
        var ids = call.Copies(history).ConvertAll(entry => entry.Id);
        CheckBlanks(call, history, ids);
        bool done = call.Has("change")
            ? clipboard.Write(ClipContent.FromText(Together(call, history, ids, out bool secret)), secret)
            : new Pasting(clipboard, new StandInPaster(), history, call.Place.Settings) { MarksPasted = call.Place.IsOpen }.Paste(ids, EnterDoes.Copy, new PasteTarget(0, null, null), plain: call.Has("plain"), answers: call.Answers(), join: JoinOf(call)) == PasteResult.OnlyCopied;
        return done ? call.Done(ids.Count == 1 ? "It's on the clipboard." : $"{ids.Count} copies are on the clipboard.", ids) : throw new CommandProblem("Another app is using the clipboard right now. Try again in a moment.");
    }

    private static string Together(Call call, History history, List<long> ids, out bool secret)
    {
        secret = ids.Any(id => history.Find(id)?.IsSensitive == true);
        return string.Join(Pasting.Between(JoinOf(call) ?? call.Place.Settings.Current.JoinWith), ids.Select(id => call.Changed(history.Load(id)?.AsPlainText().Text ?? throw new CommandProblem($"{id} has no text.", ExitCode.NotUnderstood))));
    }

    private static int Paste(Call call)
    {
        NeedsApp(call);
        var history = call.Place.History(false);
        var ids = call.Copies(history).ConvertAll(entry => entry.Id);
        CheckBlanks(call, history, ids);
        if (call.Has("in-turn"))
        {
            if (call.Has("change") || call.Has("join") || call.Has("plain") || call.Has("fill"))
                throw new CommandProblem("--in-turn pastes the copies as they are, so nothing else goes with it.", ExitCode.NotUnderstood);
            call.Place.PasteInTurn(ids);
            return call.Done(OperatingSystem.IsMacOS() ? "Each Cmd+V pastes the next one." : "Each Ctrl+V pastes the next one.", ids);
        }

        var answers = call.Answers();
        if (call.Has("type"))
        {
            if (ids.Count > 1 || call.Has("change") || call.Has("join"))
                throw new CommandProblem("--type takes one copy, and types it as it is.", ExitCode.NotUnderstood);
            return call.Place.Paste((pasting, target) => pasting.TypeOut(ids[0], target, answers)) == PasteResult.Pasted ? call.Done("Typed.") : throw new CommandProblem("It couldn't be typed there. Only texts can be, and not on every system.");
        }

        var join = JoinOf(call);
        return Pasted(call, call.Place.Paste((pasting, target) => call.Has("change")
            ? pasting.PasteText(Together(call, history, ids, out bool secret), target, secret)
            : pasting.Paste(ids, call.Has("plain") ? EnterDoes.PastePlain : EnterDoes.Paste, target, answers: answers, join: join)));
    }

    private static JoinWith? JoinOf(Call call) => call.Option("join") is not { } how ? null
        : SettingName.JoinNames.TryGetValue(how.ToLowerInvariant(), out var join) ? join : throw new CommandProblem($"--join can't be \"{how}\". It can be: {string.Join(", ", SettingName.JoinNames.Keys)}", ExitCode.NotUnderstood);

    /// <summary>The window asks for them. Here all have to be said, except for those with a usual answer.</summary>
    private static void CheckBlanks(Call call, History history, List<long> ids)
    {
        var answers = call.Answers();
        var blanks = ids.Where(id => history.Find(id)?.IsSnippet == true).SelectMany(id => SnippetText.Blanks(history.Load(id)?.Text ?? "")).ToArray();
        if (blanks.FirstOrDefault(blank => blank.Usual.Length == 0 && !answers.ContainsKey(blank.Name)) is { } missing)
            throw new CommandProblem($"This snippet asks for {missing.Name}. Say it like this: --fill {(missing.Name.Contains(' ') ? $"\"{missing.Name}=...\"" : missing.Name + "=...")}", ExitCode.NotUnderstood);
        if (answers.Keys.FirstOrDefault(name => !blanks.Any(blank => blank.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase))) is { } unknown)
            throw new CommandProblem($"There is no blank \"{unknown}\" in it.", ExitCode.NotUnderstood);
    }

    private static (uint Modifiers, uint Key)? KeysOf(Call call) => call.Option("keys") is not { } text ? null
        : KeyNames.Parse(text) is { } keys ? KeyNames.ProblemOf(call.Place.Settings.Current, "", keys.Modifiers, keys.Key) is { } problem ? throw new CommandProblem(SettingName.Said(problem, keys), ExitCode.NotUnderstood) : keys : throw new CommandProblem($"--keys can't be \"{text}\". It can be something like Ctrl+Alt+A, or none.", ExitCode.NotUnderstood);

    /// <summary>Another snippet must not lose its shortcut without a word.</summary>
    private static void NeedsFree(History history, (uint Modifiers, uint Key)? keys, long id)
    {
        if (keys is { } chosen && history.SnippetWith(chosen.Modifiers, chosen.Key, id) is { } other)
            throw new CommandProblem($"The snippet \"{Call.NameOf(other)}\" already has that shortcut. Choose another one, or take it away there first with --keys none.");
    }

    /// <summary>The running app takes them from the system, and another app may have them already.</summary>
    private static int Took(Call call, long id, int code)
    {
        foreach (var problem in call.Place.TakeSettings(null))
        {
            call.Io.Note(problem);
            code = ExitCode.Failed;
        }

        return code;
    }

    private static int PlainNow(Call call)
    {
        NeedsApp(call);
        return Pasted(call, call.Place.Paste((pasting, target) => pasting.PastePlainNow(target)));
    }

    private static int Previous(Call call)
    {
        NeedsApp(call);
        return Pasted(call, call.Place.Paste((pasting, target) => pasting.PastePrevious(target)));
    }

    private static int Pasted(Call call, PasteResult result) => result switch
    {
        PasteResult.Pasted => call.Done("Pasted."),
        PasteResult.OnlyCopied => call.Done(OperatingSystem.IsMacOS() ? "It's on the clipboard. Press Cmd+V where you want it." : "It's on the clipboard. Press Ctrl+V where you want it."),
        _ => throw new CommandProblem("There was nothing to paste, or another app is using the clipboard. Try again in a moment.")
    };

    private static void NeedsApp(Call call)
    {
        if (!call.Place.IsOpen)
            throw new CommandProblem($"OddClipboard has to run for this. Start it with: {Name} start", ExitCode.Failed);
    }

    // Keeping

    private static readonly byte[] PngStart = [0x89, (byte)'P', (byte)'N', (byte)'G'];

    private static int AddCopy(Call call)
    {
        var chosen = call.Place.Settings.Current;
        ClipContent content;
        if (call.Option("picture") is { } picture)
        {
            string path = call.FilesOf(picture).First();
            if (new FileInfo(path).Length > chosen.LargestMegabytes * 1024L * 1024)
                throw ConsoleIo.TooMuch(chosen.LargestMegabytes * 1024L * 1024);
            content = PictureOf(File.ReadAllBytes(path));
        }
        else if (call.Has("files") || call.Has("files-from"))
            content = call.FileNames() is { Count: > 0 } names ? ClipContent.FromFiles(names.SelectMany(call.FilesOf).Distinct()) : throw new CommandProblem("Which files?", ExitCode.NotUnderstood);
        else if (call.Words.Count == 0 || call.Words is ["-"])
        {
            var bytes = call.Input();
            if (bytes.AsSpan().StartsWith(PngStart))
                content = PictureOf(bytes);
            else
                content = ClipContent.FromText(TextOf(bytes));
        }
        else
            content = ClipContent.FromText(call.Text());

        if (content.IsEmpty || content.Text is { } empty && string.IsNullOrWhiteSpace(empty))
            throw new CommandProblem("There is nothing in it.");
        bool keep = call.Has("pin") || call.Has("group");
        bool secret = !keep && chosen.FindSecrets && content.Text is { } text && SecretFinder.Find(text) != SecretKind.None;
        if (secret && (chosen.SkipSecrets || !call.Place.IsOpen))
            throw new CommandProblem("This looks like a password, a key, or a card number, so it isn't kept. Say --pin to keep it all the same.");

        var history = call.Place.History(true);
        var entry = history.Add(content, Name, onlyInMemory: secret) ?? throw new CommandProblem("It couldn't be kept.");
        long id = entry.Id;
        if (keep)
            id = Kept(history, entry, call.Option("group"));
        if (call.Has("copy") && !(call.Place.Clipboard ?? throw new CommandProblem($"It's kept, but not on the clipboard. This system only keeps the clipboard while OddClipboard runs.", ExitCode.Failed)).Write(content, secret))
            throw new CommandProblem("It's kept, but another app is using the clipboard.");
        history.Trim(chosen.Limits, TimeSpan.FromMinutes(chosen.SecretMinutes));
        if (secret)
            call.Note($"It looks like a password, a key, or a card number. It is hidden, and gone after {chosen.SecretMinutes} minutes.");
        return call.Made(id);

        static string TextOf(byte[] bytes)
        {
            try
            {
                string text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes).TrimStart('\uFEFF');
                return text.EndsWith("\r\n", StringComparison.Ordinal) ? text[..^2] : text.EndsWith('\n') ? text[..^1] : text;
            }
            catch (DecoderFallbackException)
            {
                throw new CommandProblem("What is piped in is no text in UTF-8, and no PNG picture.");
            }
        }

        static ClipContent PictureOf(byte[] bytes) => PictureFiles.TryReadSize(bytes, out _, out _) ? new ClipContent([new ClipFormat(ClipFormats.Png, bytes)]) : throw new CommandProblem("Only PNG pictures can be kept as a picture. Others can be kept as files, with --files.");
    }

    private static long Kept(History history, ClipEntry entry, string? group)
    {
        if (group is null)
            history.SetPinned(entry.Id, true);
        else
            history.SetGroup(entry.Id, group);
        return entry.Id;
    }

    private static int Edit(Call call)
    {
        if (call.Words.Count == 0)
            throw new CommandProblem($"Which one?", ExitCode.NotUnderstood);
        string? name = call.Option("name"), text = (name is not null || call.Has("keys")) && call.Words.Count == 1 ? null : call.Text(1);
        var keys = KeysOf(call);
        if (text is not null && string.IsNullOrWhiteSpace(text) || name is not null && string.IsNullOrWhiteSpace(name))
            throw new CommandProblem("There is nothing in the new text.");
        var history = call.Place.History(true);
        var entry = new Call(call.Command, [call.Words[0]], new Dictionary<string, string>(), call.Io, call.Place).Copies(history)[0];
        if (keys is not null && !entry.IsSnippet)
            throw new CommandProblem("Only snippets have a shortcut.", ExitCode.NotUnderstood);
        if (text is not null && entry.Kind is ClipKind.Image or ClipKind.Files)
            throw new CommandProblem("Only texts can be edited.", ExitCode.NotUnderstood);
        NeedsFree(history, keys, entry.Id);
        if (name is not null)
            history.SetTitle(entry.Id, name);
        if (text is not null && !history.Edit(entry.Id, text))
            throw new CommandProblem($"There is no copy {call.Words[0]} anymore.", ExitCode.Failed);
        if (keys is { } chosen)
            history.SetKeys(entry.Id, chosen.Modifiers, chosen.Key);
        int code = call.Done("Saved.", [entry.Id]);
        return keys is null ? code : Took(call, entry.Id, code);
    }

    private static int SetPinned(Call call, bool pinned)
    {
        var history = call.Place.History(true);
        var entries = call.Copies(history);
        foreach (var entry in entries)
            history.SetPinned(entry.Id, pinned);
        if (call.Has("first"))
            foreach (var entry in entries.AsEnumerable().Reverse())
                history.MovePinned(entry.Id, -1_000_000);
        return call.Done(pinned ? "Pinned." : "Unpinned.", entries.Select(entry => entry.Id));
    }

    private static int PutInGroup(Call call)
    {
        if (call.Words.Count == 0 || string.IsNullOrWhiteSpace(call.Words[0]))
            throw new CommandProblem($"Which group?", ExitCode.NotUnderstood);
        var history = call.Place.History(true);
        var entries = call.Copies(history, 1);
        foreach (var entry in entries)
            history.SetGroup(entry.Id, call.Words[0]);
        return call.Done($"In the group {call.Words[0].Trim()} now.", entries.Select(entry => entry.Id));
    }

    private static int TakeOutOfGroup(Call call)
    {
        var history = call.Place.History(true);
        var entries = call.Copies(history);
        foreach (var entry in entries)
            history.SetGroup(entry.Id, null);
        return call.Done("Out of the group. It stays pinned.", entries.Select(entry => entry.Id));
    }

    private static int Snippet(Call call)
    {
        if (call.Words.Count == 0 || string.IsNullOrWhiteSpace(call.Words[0]))
            throw new CommandProblem($"What is its name?", ExitCode.NotUnderstood);
        string name = call.Words[0].Trim(), text = call.Text(1);
        var keys = KeysOf(call);
        if (string.IsNullOrWhiteSpace(text))
            throw new CommandProblem("There is nothing in the text.");
        var history = call.Place.History(true);
        var entry = history.Entries.FirstOrDefault(one => one.IsSnippet && string.Equals(one.Title, name, StringComparison.CurrentCultureIgnoreCase));
        NeedsFree(history, keys, entry?.Id ?? 0);
        if (entry is null)
            entry = history.AddSnippet(name, text, call.Option("group"));
        else
        {
            history.Edit(entry.Id, text);
            if (call.Option("group") is { } group)
                history.SetGroup(entry.Id, group);
        }

        if (keys is { } chosen)
            history.SetKeys(entry.Id, chosen.Modifiers, chosen.Key);
        int code = call.Made(entry.Id);
        return keys is null ? code : Took(call, entry.Id, code);
    }

    // Deleting

    private static int Delete(Call call)
    {
        var history = call.Place.History(!call.Has("dry-run"));
        var entries = call.Copies(history);
        var ids = entries.ConvertAll(entry => entry.Id);
        string what = entries.Count == 1 ? $"{ids[0]}" : $"{entries.Count} copies";
        if (call.Has("dry-run"))
        {
            Print(call, entries);
            call.Note($"Would delete {what}.");
            return ExitCode.Done;
        }

        if (call.Io.CanAsk && !call.Has("yes"))
            foreach (var entry in entries)
                call.Io.Note(Shown(call, entry));
        if (!call.IsSure($"Delete {what} for good?"))
            return Nothing();
        history.Delete([.. ids]);
        if (ids.Exists(id => history.Find(id) is not null))
            throw new CommandProblem("That couldn't be deleted. Try again in a moment.");
        return call.Done(entries.Count == 1 ? "Deleted." : $"Deleted {entries.Count} copies.", ids);
    }

    private static int Nothing()
    {
        throw new CommandProblem("Nothing was changed.", ExitCode.NeedsYes);
    }

    private static int Forget(Call call)
    {
        var history = call.Place.History(true);
        if (!history.Copies.Any())
            throw new CommandProblem("The history is empty.", ExitCode.Failed);
        return history.ForgetNewest() ? call.Done("The last copy is gone from the history.") : throw new CommandProblem("That couldn't be deleted. Try again in a moment.");
    }

    private static int Clear(Call call)
    {
        var history = call.Place.History(!call.Has("dry-run"));
        bool pinned = call.Has("pinned");
        DateTime? since = call.Number("last") is { } minutes ? DateTime.UtcNow.AddMinutes(-minutes) : null;
        int count = history.Copies.Count(entry => (pinned || !entry.IsPinned && entry.Group is null) && (since is null || entry.Added >= since));
        if (call.Has("dry-run"))
        {
            call.Line($"Would delete {count} {(count == 1 ? "copy" : "copies")}.");
            return ExitCode.Done;
        }

        if (!call.IsSure($"Delete {count} {(count == 1 ? "copy" : "copies")} for good?{(pinned ? "" : " Pinned copies stay.")} Snippets stay."))
            return Nothing();
        if (!history.Clear(keepPinned: !pinned, since: since))
            throw new CommandProblem("That couldn't be deleted. Try again in a moment.");
        return call.Done($"Deleted {count} {(count == 1 ? "copy" : "copies")}.");
    }

    // The app

    private static int OpenLink(Call call)
    {
        var history = call.Place.History(false);
        var entry = call.Copies(history)[0];
        if (call.Has("page"))
        {
            call.Place.Open(PageOf(history, entry.Id) ?? throw new CommandProblem($"{entry.Id} doesn't say which page it is from."));
            return call.Done("Opened.", [entry.Id]);
        }

        if (entry.Kind != ClipKind.Link || history.Load(entry.Id)?.Text is not { } text || TextRules.WebAddress(text) is not { } link)
            throw new CommandProblem($"{entry.Id} is no link to the web.");
        call.Place.Open(link);
        return call.Done("Opened.", [entry.Id]);
    }

    private static int OpenFolder(Call call)
    {
        var history = call.Place.History(false);
        var entry = call.Copies(history)[0];
        if (entry.Kind != ClipKind.Files || history.Load(entry.Id) is not { Files: [var file, ..] })
            throw new CommandProblem($"{entry.Id} is no file.");
        if (Path.GetDirectoryName(file) is not { } folder || !Directory.Exists(folder))
            throw new CommandProblem($"The folder of {file} is not there anymore.");
        call.Place.Open(folder);
        return call.Done("Opened.", [entry.Id]);
    }

    /// <summary>Where on the web something was copied, when the browser said it. Null for anything but the web.</summary>
    public static string? PageOf(History history, long id) =>
        history.Load(id)?.Get(ClipFormats.HtmlSource) is { } data && Encoding.UTF8.GetString(data) is var page && page.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? TextRules.WebAddress(page) : null;

    private static int ChangeText(Call call)
    {
        if (call.Words.Count == 0)
            throw new CommandProblem($"How? There are: {string.Join(", ", Transforms.All.Select(one => one.Id))}", ExitCode.NotUnderstood);
        if (Transforms.Find(call.Words[0]) is null)
            Call.ChangeBy(call.Words[0], "");
        string changed = Call.ChangeBy(call.Words[0], call.Text(1));
        if (call.IsJson)
            call.Text("text", changed);
        else
            call.Line(changed);
        return ExitCode.Done;
    }

    private static int Check(Call call)
    {
        string found = SecretFinder.Find(call.Text().Trim()) switch { SecretKind.CardNumber => "card number", SecretKind.PrivateKey => "private key", SecretKind.AccessKey => "access key", SecretKind.Password => "password", _ => "no" };
        if (call.IsJson)
            call.Json(json =>
            {
                json.WriteStartObject();
                json.WriteBoolean("secret", found != "no");
                json.WriteString("kind", found == "no" ? null : found);
                json.WriteEndObject();
            });
        else
            call.Line(found);
        return ExitCode.Done;
    }

    private static int Pause(Call call)
    {
        int minutes = 0;
        if (call.Words.Count > 0 && !(int.TryParse(call.Words[0], NumberStyles.None, CultureInfo.InvariantCulture, out minutes) && minutes is > 0 and <= 525_600))
            throw new CommandProblem($"How many minutes? \"{call.Words[0]}\" can't be it. It has to be a number from 1 on.", ExitCode.NotUnderstood);
        Change(call, all => (all.IsPaused, all.PausedUntil) = (true, minutes > 0 ? DateTime.UtcNow.AddMinutes(minutes) : null));
        return call.Done(minutes > 0 ? $"Paused for {minutes} {(minutes == 1 ? "minute" : "minutes")}." : "Paused. New copies are not kept.");
    }

    private static int Resume(Call call)
    {
        Change(call, all => (all.IsPaused, all.PausedUntil) = (false, null));
        return call.Done("New copies are kept again.");
    }

    private static void Change(Call call, Action<Settings> change)
    {
        if (!call.Place.Settings.Change(change))
            throw new CommandProblem($"The settings can't be saved in {call.Place.DataFolder}.");
    }

    private static int Status(Call call)
    {
        var place = call.Place;
        var chosen = place.Settings.Current;
        History? history = null;
        string? problem = place.Problem;
        try { history = place.History(false); }
        catch (CommandProblem trouble) { problem = trouble.Message; }
        int copies = history?.Copies.Count() ?? 0, snippets = history?.Entries.Count(entry => entry.IsSnippet) ?? 0, pinned = history?.Copies.Count(entry => entry.IsPinned) ?? 0;
        long bytes = history?.Entries.Sum(entry => entry.Size) ?? 0;
        if (call.IsJson)
        {
            call.Json(json =>
            {
                json.WriteStartObject();
                json.WriteString("version", place.Version);
                json.WriteBoolean("running", place.IsOpen);
                json.WriteBoolean("paused", chosen.IsPausedNow);
                json.WriteString("pausedUntil", chosen.IsPausedNow && chosen.PausedUntil is { } until ? until.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture) : null);
                json.WriteNumber("copies", copies);
                json.WriteNumber("pinned", pinned);
                json.WriteNumber("snippets", snippets);
                json.WriteNumber("bytes", bytes);
                json.WriteBoolean("encrypted", history is not { Start: HistoryStart.OnlyInMemory });
                json.WriteString("folder", place.DataFolder);
                json.WriteString("problem", problem);
                json.WriteEndObject();
            });
            return ExitCode.Done;
        }

        call.Line($"OddClipboard {place.Version}, {(!place.IsOpen ? "closed" : chosen.IsPausedNow ? chosen.PausedUntil is { } end ? $"paused until {end.ToLocalTime():HH:mm}" : "paused" : "running")}");
        call.Line($"{copies} {(copies == 1 ? "copy" : "copies")}, {pinned} pinned, {snippets} {(snippets == 1 ? "snippet" : "snippets")}, {bytes / 1024.0 / 1024:0.0} MB");
        call.Line(place.DataFolder);
        if (problem is not null)
            call.Line(problem);
        return ExitCode.Done;
    }

    private static int SetSettings(Call call)
    {
        var file = call.Place.Settings;
        if (call.Words.Count == 0)
        {
            WriteSettings(call, SettingName.All, file.Current);
            return ExitCode.Done;
        }

        string name = call.Words[0].ToLowerInvariant();
        if (name is "export" or "import" or "reset")
            return MoveSettings(call, name);
        var setting = SettingName.All.FirstOrDefault(one => one.Name == name)
            ?? throw new CommandProblem($"There is no setting \"{name}\".{Near(name, SettingName.All.Select(one => one.Name), "")}", ExitCode.NotUnderstood);
        if (call.Words.Count == 1)
        {
            if (call.IsJson)
                WriteSettings(call, [setting], file.Current);
            else
                call.Line(setting.Get(file.Current));
            return ExitCode.Done;
        }

        string value = string.Join(' ', call.Words.Skip(1));
        if (!setting.Set(SettingsFile.Read(file.Export()), value)) // first on a copy of them
            throw new CommandProblem($"{name} can't be \"{value}\". It can be: {setting.Values}", ExitCode.NotUnderstood);
        if (call.Has("dry-run"))
        {
            call.Line($"Would change {name} from {setting.Get(file.Current)} to {value}.");
            return ExitCode.Done;
        }

        Change(call, all => setting.Set(all, value));
        return Took(call, $"{name} is {setting.Get(file.Current)} now.", setting.Property);
    }

    /// <summary>The settings are saved, but the system may not have taken all of them.</summary>
    private static int Took(Call call, string sentence, string? changed = null)
    {
        var problems = call.Place.TakeSettings(changed);
        foreach (var problem in problems)
            call.Io.Note(problem);
        return problems.Count > 0 ? ExitCode.Failed : call.Done(sentence);
    }

    private static void WriteSettings(Call call, IReadOnlyList<SettingName> settings, Settings current)
    {
        if (!call.IsJson)
        {
            foreach (var setting in settings)
                call.Line($"{setting.Name,-20} {setting.Get(current)}");
            return;
        }

        foreach (var setting in settings)
            call.Json(json =>
            {
                string value = setting.Get(current);
                json.WriteStartObject();
                json.WriteString("name", setting.Name);
                json.WritePropertyName("value");
                if (setting.IsText)
                    json.WriteStringValue(value);
                else if (value is "on" or "off")
                    json.WriteBooleanValue(value == "on");
                else
                    json.WriteNumberValue(long.Parse(value, CultureInfo.InvariantCulture));
                json.WriteEndObject();
            });
    }

    private static int MoveSettings(Call call, string what)
    {
        var file = call.Place.Settings;
        if (what == "reset")
        {
            if (call.Has("dry-run"))
            {
                call.Line("Would set everything back to how it was at first, except for the shortcut.");
                return ExitCode.Done;
            }

            if (!call.IsSure("Set all settings back to how they were at first?"))
                return Nothing();
            if (!file.Reset())
                throw new CommandProblem($"The settings can't be saved in {call.Place.DataFolder}.");
            return Took(call, "The settings are as they were at first.");
        }

        string name = call.Words.Count > 1 ? call.Words[1] : "-";
        if (what == "export")
        {
            if (name == "-")
            {
                call.Io.Write(file.Export());
                return ExitCode.Done;
            }

            call.WriteFile(name, file.Export());
            call.Line(call.FullPath(name));
            return ExitCode.Done;
        }

        var bytes = name == "-" ? call.Input(1) : File.ReadAllBytes(call.FilesOf(name).First());
        try
        {
            if (call.Has("dry-run"))
            {
                WriteSettings(call, SettingName.All, SettingsFile.Read(bytes));
                return ExitCode.Done;
            }

            if (!file.Import(bytes))
                throw new CommandProblem($"The settings can't be saved in {call.Place.DataFolder}.");
        }
        catch (JsonException)
        {
            throw new CommandProblem("That file has no settings of OddClipboard in it.");
        }

        return Took(call, "The settings are imported.");
    }

    private static int LeaveOut(Call call)
    {
        var current = call.Place.Settings.Current.LeftOutApps;
        if (call.Words.Count == 0)
        {
            var apps = current.Order(StringComparer.OrdinalIgnoreCase);
            if (call.IsJson)
                foreach (var app in apps)
                    call.Text("app", app);
            else
                foreach (var app in apps)
                    call.Line(app);
            return ExitCode.Done;
        }

        var names = call.Words.Select(word => word.Trim()).Where(word => word.Length > 0).ToArray();
        if (call.Has("remove"))
        {
            if (names.FirstOrDefault(name => !current.Contains(name, StringComparer.OrdinalIgnoreCase)) is { } missing)
                throw new CommandProblem($"{missing} is not left out. See: {Name} leave-out", ExitCode.Failed);
            Change(call, all => all.LeftOutApps.RemoveAll(app => names.Contains(app, StringComparer.OrdinalIgnoreCase)));
            return call.Done($"Copies from {string.Join(", ", names)} are kept again.");
        }

        if (call.Has("delete-copies") && !call.IsSure($"Delete all copies from {string.Join(", ", names)} for good?"))
            return Nothing();
        Change(call, all => all.LeftOutApps.AddRange(names.Except(all.LeftOutApps, StringComparer.OrdinalIgnoreCase)));
        if (call.Has("delete-copies"))
            foreach (var name in names)
                if (!call.Place.History(true).DeleteFrom(name))
                    throw new CommandProblem($"Copies from {string.Join(", ", names)} are never kept, but the old ones couldn't be deleted. Try again in a moment.");
        return call.Done($"Copies from {string.Join(", ", names)} are never kept.");
    }

    // Rules

    private static int RulesOf(Call call)
    {
        var rules = call.Place.Settings.Current.Rules;
        string what = call.Words.Count == 0 ? "" : call.Words[0].ToLowerInvariant();
        switch (what)
        {
            case "":
                for (int i = 0; i < rules.Count; i++)
                    WriteRule(call, i + 1, rules[i]);
                return ExitCode.Done;
            case "add":
                var rule = RuleOf(call);
                if (Rules.ProblemOf(rule) is { } problem)
                    throw new CommandProblem(problem, ExitCode.NotUnderstood);
                Change(call, all => all.Rules.Add(rule));
                return call.Done($"Rule {call.Place.Settings.Current.Rules.Count} is on.");
            case "try":
                string text = call.Text(1);
                var (kept, group) = Rules.Apply(rules, ClipContent.FromText(text), text, call.Option("app"));
                if (call.IsJson)
                    call.Json(json =>
                    {
                        json.WriteStartObject();
                        json.WriteBoolean("kept", kept is not null);
                        json.WriteString("text", kept?.Text);
                        json.WriteString("group", group);
                        json.WriteEndObject();
                    });
                else
                    call.Line(kept is null ? "It isn't kept." : (kept.Text ?? "") + (group is null ? "" : $"\nIn the group {group}."));
                return ExitCode.Done;
            case "remove" or "on" or "off":
                if (call.Words.Count != 2 || !int.TryParse(call.Words[1], NumberStyles.None, CultureInfo.InvariantCulture, out int number))
                    throw new CommandProblem($"Which rule? Say its number from: {Name} rules", ExitCode.NotUnderstood);
                if (number < 1 || number > rules.Count)
                    throw new CommandProblem($"There is no rule {number}.", ExitCode.Failed);
                Change(call, all =>
                {
                    if (what == "remove")
                        all.Rules.RemoveAt(number - 1);
                    else
                        all.Rules[number - 1].IsOff = what == "off";
                });
                return call.Done(what == "remove" ? $"Rule {number} is gone." : $"Rule {number} is {what}.");
            default:
                throw new CommandProblem($"There is no \"{call.Words[0]}\" for rules. There are: add, try, on, off, remove", ExitCode.NotUnderstood);
        }
    }

    private static CopyRule RuleOf(Call call)
    {
        string[] ways = ["skip", "replace", "change", "group"];
        if (ways.Count(call.Has) != 1)
            throw new CommandProblem("What should the rule do? Say one of --skip, --replace, --change, or --group.", ExitCode.NotUnderstood);
        string way = ways.First(call.Has);
        return new CopyRule
        {
            Find = string.Join(' ', call.Words.Skip(1)), IsPattern = call.Has("pattern"), App = call.Option("app") ?? "", With = way == "skip" ? "" : call.Option(way) ?? "",
            Does = way switch { "replace" => RuleDoes.Replace, "change" => RuleDoes.Change, "group" => RuleDoes.Group, _ => RuleDoes.Skip }
        };
    }

    private static void WriteRule(Call call, int number, CopyRule rule)
    {
        string does = rule.Does.ToString().ToLowerInvariant();
        if (call.IsJson)
            call.Json(json =>
            {
                json.WriteStartObject();
                json.WriteNumber("number", number);
                json.WriteBoolean("on", !rule.IsOff);
                json.WriteString("find", rule.Find);
                json.WriteBoolean("pattern", rule.IsPattern);
                json.WriteString("app", rule.App);
                json.WriteString("does", does);
                json.WriteString("with", rule.With);
                json.WriteEndObject();
            });
        else
            call.Line($"{number,3}  {(rule.IsOff ? "off" : "on "),-3}  {(rule.Find.Length > 0 ? rule.IsPattern ? $"/{rule.Find}/ " : $"\"{rule.Find}\" " : "")}{(rule.App.Length > 0 ? $"from {rule.App} " : "")}-> {does}{(rule.Does == RuleDoes.Skip ? "" : $" \"{rule.With}\"")}");
    }

    // Other computers

    /// <summary>Through a pipe, so that it is not kept in the list of what was typed in this terminal.</summary>
    private static string Password(Call call, string rest)
    {
        if (!call.Io.HasInput)
            throw new CommandProblem($"Send the password through a pipe, so that it isn't kept in the history of this terminal: echo my-password | {Name} {rest}", ExitCode.NotUnderstood);
        return Encoding.UTF8.GetString(call.Io.ReadInput(4096)).TrimStart('\uFEFF').TrimEnd('\r', '\n', ' ');
    }

    private static int Export(Call call)
    {
        if (call.Words.Count == 0)
            throw new CommandProblem("Into which file?", ExitCode.NotUnderstood);
        string password = Password(call, "export " + call.Words[0]);
        using var file = new MemoryStream();
        try
        {
            int count = HistoryBackup.Export(call.Place.History(false), file, password);
            call.WriteFile(call.Words[0], file.GetBuffer().AsSpan(0, (int)file.Length));
            if (call.IsJson)
                call.Json(json =>
                {
                    json.WriteStartObject();
                    json.WriteString("file", call.FullPath(call.Words[0]));
                    json.WriteNumber("copies", count);
                    json.WriteEndObject();
                });
            else
                call.Line(call.FullPath(call.Words[0]));
            return ExitCode.Done;
        }
        catch (SyncProblem problem)
        {
            throw new CommandProblem(problem.Message, ExitCode.NotUnderstood);
        }
        catch (Exception ex) when (ex is OutOfMemoryException || ex.Message.Contains("too long", StringComparison.OrdinalIgnoreCase))
        {
            throw new CommandProblem("The history is too large for one file.");
        }
    }

    private static int Import(Call call)
    {
        if (call.Words.Count == 0)
            throw new CommandProblem("From which file?", ExitCode.NotUnderstood);
        string path = call.FilesOf(call.Words[0]).First();
        try
        {
            string? password = OtherHistories.IsOne(path) ? null : Password(call, "import " + call.Words[0]);
            var added = HistoryFile.Add(call.Place.History(true), call.Place.Settings, path, password);
            if (added.Secrets > 0)
                call.Io.Note($"{added.Secrets} more look like a password or a card number, and stayed out.");
            if (added.IsRoomier)
                call.Io.Note("The limits of your history are higher now, so that none of them is deleted. See: oddclipboard settings");
            if (!added.IsWhole)
                throw new CommandProblem($"The file is damaged. {added.Count} copies were still in it, {added.New} of them new.");
            return call.Done($"{added.Count} copies were in it, {added.New} of them new.");
        }
        catch (SyncProblem problem)
        {
            throw new CommandProblem(problem.Message);
        }
    }

    private static int Sync(Call call)
    {
        string what = call.Words.Count == 0 ? "" : call.Words[0].ToLowerInvariant();
        string? folder = call.Place.Settings.Current.SyncFolder;
        if (what is not ("" or "on" or "off" or "now"))
            throw new CommandProblem($"There is no \"{call.Words[0]}\" for sync. There are: on, off, now", ExitCode.NotUnderstood);
        if (what is "" or "now" or "off" && call.Words.Count > 1)
            throw new CommandProblem($"\"{call.Words[1]}\" is too much.", ExitCode.NotUnderstood);
        if (what == "" && call.Place.Sync is null)
        {
            WriteSync(call, folder, null, null);
            return ExitCode.Done;
        }

        NeedsApp(call);
        var sync = call.Place.Sync!;
        try
        {
            switch (what)
            {
                case "on":
                    if (call.Words.Count < 2)
                        throw new CommandProblem("Which folder? Choose one that all your computers see, like that of Dropbox.", ExitCode.NotUnderstood);
                    string password = Password(call, "sync on " + string.Join(' ', call.Words.Skip(1)));
                    sync.TurnOn(call.FullPath(string.Join(' ', call.Words.Skip(1))), password);
                    sync.Now();
                    return call.Done("Your copies are shared through this folder. Do the same on your other computers, with the same password.");
                case "off":
                    sync.TurnOff();
                    return call.Done("Copies are not shared anymore. What is in the folder stays there.");
                case "now" when folder is null:
                    throw new CommandProblem($"Sharing is off. Turn it on with: {Name} sync on FOLDER", ExitCode.Failed);
                case "now":
                    sync.Now();
                    return call.Done("Everything is the same on both sides.");
                default:
                    WriteSync(call, folder, sync.Done, sync.Problem);
                    return ExitCode.Done;
            }
        }
        catch (SyncProblem problem)
        {
            throw new CommandProblem(problem.Message);
        }
    }

    private static void WriteSync(Call call, string? folder, DateTime? done, string? problem)
    {
        if (call.IsJson)
            call.Json(json =>
            {
                json.WriteStartObject();
                json.WriteBoolean("on", folder is not null);
                json.WriteString("folder", folder);
                json.WriteString("done", done?.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture));
                json.WriteString("problem", problem);
                json.WriteEndObject();
            });
        else
            call.Line(folder is null ? "Copies stay on this computer." : problem ?? $"Copies are shared through {folder}{(done is { } time ? $", last at {time.ToLocalTime():HH:mm}" : "")}.");
    }

    /// <summary>The only one that opens a window. It also starts the app.</summary>
    private static int OpenWindow(Call call)
    {
        switch (call.Words.Count == 0 ? "" : call.Words[0].ToLowerInvariant())
        {
            case "": call.Place.Show(); break;
            case "settings": call.Place.ShowSettings(null); break;
            case "snippets": call.Place.ShowSettings("snippets"); break;
            default: throw new CommandProblem($"There is no window \"{call.Words[0]}\". There are: settings, snippets", ExitCode.NotUnderstood);
        }

        return ExitCode.Done;
    }

    private static int Start(Call call)
    {
        if (call.Place.IsOpen)
            return call.Done("OddClipboard is running already.");
        call.Place.Start();
        return call.Done("OddClipboard is running.");
    }

    private static int Quit(Call call)
    {
        if (!call.Place.IsOpen)
            return call.Done("OddClipboard is closed already.");
        call.Place.Quit();
        return call.Done("OddClipboard is closed.");
    }

    private static int Update(Call call)
    {
        string? newest = call.Place.FindUpdate();
        if (call.IsJson)
            call.Json(json =>
            {
                json.WriteStartObject();
                json.WriteString("version", call.Place.Version);
                json.WriteString("newest", newest ?? call.Place.Version);
                json.WriteBoolean("update", newest is not null);
                json.WriteEndObject();
            });
        else
            call.Line(newest is null ? $"OddClipboard {call.Place.Version} is the newest version." : $"OddClipboard {newest} is here. You have {call.Place.Version}.");
        if (newest is null || call.Has("check"))
            return ExitCode.Done;
        call.Note("Downloading it. OddClipboard starts again when it is done.");
        call.Place.InstallUpdate();
        return ExitCode.Done;
    }

    private static int News(Call call)
    {
        if (call.IsJson)
            call.Text("text", call.Place.News.TrimEnd());
        else
            call.Line(call.Place.News.TrimEnd());
        return ExitCode.Done;
    }

    private static int LogFolder(Call call)
    {
        if (call.IsJson)
            call.Text("folder", call.Place.LogFolder);
        else
            call.Line(call.Place.LogFolder);
        return ExitCode.Done;
    }

    private static int WriteCompletions(Call call)
    {
        string shell = call.Words.Count > 0 ? call.Words[0].ToLowerInvariant() : "";
        call.Io.Write(Encoding.UTF8.GetBytes(Completions.For(shell) ?? throw new CommandProblem("For which shell? There are: powershell, bash, zsh, fish", ExitCode.NotUnderstood)));
        return ExitCode.Done;
    }
}
