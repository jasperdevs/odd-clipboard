namespace OddClipboard.Commands;

/// <summary>An option of a command. <paramref name="Value"/> is what follows it, if anything does.</summary>
public sealed record Option(string Name, string? Value, string About, char? Short = null)
{
    /// <summary>As the help shows it.</summary>
    public string Text => $"{(Short is { } letter ? $"-{letter}, " : "")}--{Name}{(Value is null ? "" : " " + Value)}";
}

/// <summary>One command: what the help and the completions say about it, and what it does.</summary>
/// <param name="Words">What follows its name. What is in square brackets can be missing, and three periods mean one or more.</param>
/// <param name="About">A sentence that starts with a verb.</param>
/// <param name="Examples">Without the name of the program, unless they begin with another one.</param>
public sealed record Command(string Name, string Words, string About, string[] Examples, Option[] Options, Func<Call, int> Run)
{
    /// <summary>It works with nothing but what is typed or piped in. The app and the history are left alone.</summary>
    public bool IsAlone { get; init; }

    /// <summary>Another name that works too. The help doesn't show it.</summary>
    public string? Also { get; init; }

    public IEnumerable<string> FullExamples => Examples.Select(example => example.Contains("| oddclipboard ", StringComparison.Ordinal) ? example : "oddclipboard " + example);
}

/// <summary>Everything that OddClipboard can be told from a terminal. The names and rules are those of all Odd apps.</summary>
public static partial class CommandLine
{
    private static readonly Option Yes = new("yes", null, "don't ask, the answer is yes"), DryRun = new("dry-run", null, "show what would happen, and change nothing"),
        Json = new("json", null, "write the result as JSON, one object on each line"), Quiet = new("quiet", null, "no notes, only results and errors"),
        Output = new("output", "PATH", "where the result goes. - writes to a pipe", 'o'), FilesFrom = new("files-from", "FILE", "take the names from this file, one on each line. - reads a pipe"),
        Secrets = new("secrets", null, "also show what looks like a key or a card number"), Plain = new("plain", null, "without fonts and colors"),
        ChangeOption = new("change", "HOW", "change the text on its way, such as upper"),
        Kind = new("kind", "KIND", "only text, link, color, picture, file, pinned, or snippet"), Limit = new("limit", "NUMBER", "at most this many");

    /// <summary>For every command.</summary>
    public static IReadOnlyList<Option> Everywhere { get; } = [new("help", null, "show how it works", 'h'), new("version", null, "show the version")];

    public static IReadOnlyList<Command> All { get; } =
    [
        new("list", "[NUMBER]", "Lists the newest copies, 20 if you don't say.", ["list", "list 5 --kind link", "list --json"],
            [Kind, new("group", "NAME", "only this group"), new("app", "NAME", "only from this app"), Limit, Secrets, Json, Quiet], List),
        new("search", "WORDS...", "Finds copies, also with typing mistakes and by the words in pictures.", ["search invoice", "search berlin adress --limit 3"], [Kind, Limit, Secrets, Json, Quiet], Search),
        new("get", "COPY...", "Writes a copy to the output or into a file.", ["get newest", "get 42 -o picture.png", "get 41 42 --change trim"],
            [Output, Plain with { About = "only the words. That is how it is without --html" }, ChangeOption, new("words", null, "the words in a picture"), new("html", null, "the formatted text as HTML"), Secrets, Yes, Json, Quiet], Get),
        new("copy", "COPY...", "Puts a copy on the clipboard, or several, one on each line.", ["copy 42", "copy 41 42 --plain", "copy Address"], [Plain, ChangeOption, Json, Quiet], Copy),
        new("paste", "COPY...", "Pastes copies into the window in front.", ["paste newest", "paste 41 42 --plain"], [Plain, ChangeOption, Json, Quiet], Paste),
        new("paste-plain", "", "Pastes your last copy as plain text into the window in front.", ["paste-plain"], [Json, Quiet], PlainNow) { Also = "plain" },
        new("add", "[TEXT...]", "Keeps a text, a picture, or files, also from a pipe.", ["add \"See you at eight\"", "git log -1 | oddclipboard add --copy", "add --files report.pdf *.png"],
            [new("files", null, "the names are files"), FilesFrom, new("picture", "FILE", "keep this PNG picture"), new("copy", null, "also put it on the clipboard"), new("pin", null, "pin it, so that it stays"), new("group", "NAME", "put it in this group"), Json, Quiet], AddCopy),
        new("edit", "COPY [TEXT...]", "Changes the text of a copy or a snippet.", ["edit 42 \"The new text\"", "sort list.txt | oddclipboard edit 42 -", "edit Address --name \"Home address\""], [new("name", "NAME", "give a snippet another name"), Json, Quiet], Edit),
        new("pin", "COPY...", "Pins copies, so that they stay.", ["pin 42", "pin newest"], [Json, Quiet], call => SetPinned(call, true)),
        new("unpin", "COPY...", "Unpins copies.", ["unpin 42"], [Json, Quiet], call => SetPinned(call, false)),
        new("group", "NAME COPY...", "Puts copies in a group, and pins them.", ["group Work 41 42"], [Json, Quiet], PutInGroup),
        new("ungroup", "COPY...", "Takes copies out of their group.", ["ungroup 42"], [Json, Quiet], TakeOutOfGroup),
        new("groups", "", "Lists the groups.", ["groups"], [Json, Quiet], Groups),
        new("snippets", "", "Lists your snippets.", ["snippets", "snippets --json"], [Json, Quiet], Snippets),
        new("snippet", "NAME [TEXT...]", "Makes a snippet, or changes the one with this name.", ["snippet Address \"12 Hill Street\"", "get 42 | oddclipboard snippet Reply --group Support"], [new("group", "NAME", "put it in this group"), Json, Quiet], Snippet),
        new("delete", "COPY...", "Deletes copies or snippets for good.", ["delete 41 42 --yes", "delete newest --dry-run"], [Yes, DryRun, Json, Quiet], Delete),
        new("forget", "", "Deletes what was copied last.", ["forget"], [Json, Quiet], Forget),
        new("clear", "", "Deletes the history. Pinned copies and snippets stay.", ["clear --yes", "clear --dry-run"], [new("pinned", null, "also what you pinned"), Yes, DryRun, Json, Quiet], Clear),
        new("open-link", "COPY", "Opens a link in the browser.", ["open-link newest"], [Json, Quiet], OpenLink),
        new("open-folder", "COPY", "Opens the folder of a file.", ["open-folder 42"], [Json, Quiet], OpenFolder),
        new("change", "HOW [TEXT...]", "Changes a text, and keeps nothing.", ["change upper hello", "curl -s example.com/data | oddclipboard change json"], [Json, Quiet], ChangeText) { IsAlone = true },
        new("check", "[TEXT...]", "Says whether a text looks like a key or a card number.", ["check \"4111 1111 1111 1111\""], [Json, Quiet], Check) { IsAlone = true },
        new("pause", "[MINUTES]", "Stops keeping what you copy.", ["pause", "pause 15"], [Json, Quiet], Pause),
        new("resume", "", "Keeps what you copy again.", ["resume"], [Json, Quiet], Resume),
        new("leave-out", "[APP...]", "Never keeps copies from these apps, or lists them.", ["leave-out", "leave-out keepass.exe", "leave-out keepass.exe --remove"],
            [new("remove", null, "keep copies from them again"), new("delete-copies", null, "also delete the copies that are there"), Yes, Json, Quiet], LeaveOut),
        new("settings", "[NAME] [VALUE]", "Shows all settings, shows one, or changes one.", ["settings", "settings keep-days 30", "settings export settings.json", "settings import settings.json", "settings reset --yes"], [Yes, DryRun, Json, Quiet], SetSettings),
        new("status", "", "Says whether OddClipboard runs, and how much is kept.", ["status", "status --json"], [Json, Quiet], Status),
        new("open", "[WINDOW]", "Opens the window with your copies, or the settings.", ["open", "open settings", "open snippets"], [Json, Quiet], OpenWindow) { Also = "show" },
        new("start", "", "Starts OddClipboard in the background.", ["start"], [Json, Quiet], Start),
        new("quit", "", "Closes OddClipboard.", ["quit"], [Json, Quiet], Quit),
        new("update", "", "Gets the newest version.", ["update --check", "update"], [new("check", null, "only say if there is one"), Json, Quiet], Update),
        new("news", "", "Says what's new in this version.", ["news"], [Json, Quiet], News),
        new("log", "", "Says where the log is.", ["log"], [Json, Quiet], LogFolder),
        new("completions", "SHELL", "Writes completions for powershell, bash, zsh, or fish.", ["completions powershell >> $PROFILE", "completions bash >> ~/.bashrc", "completions zsh >> ~/.zshrc", "completions fish > ~/.config/fish/completions/oddclipboard.fish"], [], WriteCompletions) { IsAlone = true },
        new("help", "[COMMAND]", "Shows all commands, or one with its options and examples.", ["help add"], [], call => Help(call)) { IsAlone = true },
    ];

    public static Command? Find(string name) => All.FirstOrDefault(command => command.Name == name || command.Also == name);
}
