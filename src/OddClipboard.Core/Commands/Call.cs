using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using OddClipboard.Platform;

namespace OddClipboard.Commands;

/// <summary>What the commands work on: the open app, or its folder while it is closed.</summary>
public interface ICommandPlace
{
    /// <summary>The app runs, and this is done inside of it.</summary>
    bool IsOpen { get; }
    string Version { get; }
    string DataFolder { get; }
    string LogFolder { get; }

    /// <summary>What changed in this version, as text.</summary>
    string News { get; }
    SettingsFile Settings { get; }

    /// <summary>Throws a <see cref="CommandProblem"/> when it can't be opened. Never makes a new one in the place of one that can't be read.</summary>
    History History(bool toChange);

    /// <summary>Null when this system only keeps the clipboard while the app runs.</summary>
    IClipboard? Clipboard { get; }

    /// <summary>Throws a <see cref="CommandProblem"/> when a change could not be written, and would be gone with the command.</summary>
    void CheckSaved() { }

    /// <summary>Where the clipboard can't be seen, why.</summary>
    string? Problem { get; }
    PasteResult Paste(Func<Pasting, PasteTarget, PasteResult> paste);

    /// <summary>After settings changed: what the system keeps for them. Returns what did not work.</summary>
    /// <param name="changed">The property that was changed, or null for several.</param>
    IReadOnlyList<string> TakeSettings(string? changed);
    /// <summary>Has them ready, and each Ctrl+V pastes the next one.</summary>
    void PasteInTurn(IReadOnlyList<long> ids);

    /// <summary>Null while the app is closed.</summary>
    FolderSync? Sync { get; }
    void Show();
    /// <summary>Null for the first page.</summary>
    void ShowSettings(string? page);
    void Start();
    void Quit();
    void Open(string address);

    /// <summary>The newest version, or null when this is it.</summary>
    string? FindUpdate();
    void InstallUpdate();
}

/// <summary>One command as it was typed, with what it needs to work and to answer.</summary>
public sealed class Call(Command command, IReadOnlyList<string> words, IReadOnlyDictionary<string, string> options, ICommandIo io, ICommandPlace place)
{
    public Command Command => command;
    public IReadOnlyList<string> Words => words;
    public ICommandIo Io => io;
    public ICommandPlace Place => place;
    public bool Has(string option) => options.ContainsKey(option);
    public string? Option(string name) => options.GetValueOrDefault(name);
    public bool IsJson => Has("json");

    public int? Number(string option)
    {
        if (Option(option) is not { } text)
            return null;
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int number) && number > 0 ? number : throw new CommandProblem($"--{option} needs a number, not \"{text}\".", ExitCode.NotUnderstood);
    }

    // Answers

    public void Line(string line) => io.Write(Encoding.UTF8.GetBytes((io.ShowsOutput ? ForTerminal(line) : line) + "\n"));

    /// <summary>Something for whoever sits there. Not with --quiet or --json.</summary>
    public void Note(string line)
    {
        if (!Has("quiet") && !IsJson)
            io.Note(ForTerminal(line));
    }

    /// <summary>Copies can hold codes that move the cursor or change the title of a terminal.</summary>
    internal static string ForTerminal(string text) => text.Any(IsCode) ? string.Concat(text.Where(letter => !IsCode(letter))) : text;
    private static bool IsCode(char letter) => char.IsControl(letter) && letter is not ('\n' or '\r' or '\t');

    public void Json(Action<Utf8JsonWriter> write)
    {
        using var bytes = new MemoryStream();
        using (var json = new Utf8JsonWriter(bytes, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
            write(json);
        bytes.WriteByte((byte)'\n');
        io.Write(bytes.ToArray());
    }

    /// <summary>A result that is only one text.</summary>
    public void Text(string name, string text) => Json(json =>
    {
        json.WriteStartObject();
        json.WriteString(name, text);
        json.WriteEndObject();
    });

    private void Ids(IEnumerable<long> ids)
    {
        foreach (long id in ids)
            Json(json =>
            {
                json.WriteStartObject();
                json.WriteNumber("id", id);
                json.WriteEndObject();
            });
    }

    /// <summary>The end of a command that changed something: a sentence, or the numbers of what was changed.</summary>
    public int Done(string sentence, IEnumerable<long>? ids = null)
    {
        place.CheckSaved();
        if (IsJson)
            Ids(ids ?? []);
        else
            Note(sentence);
        return ExitCode.Done;
    }

    /// <summary>A new copy. Its number is the result, so that the next command can go on with it.</summary>
    public int Made(long id)
    {
        place.CheckSaved();
        if (IsJson)
            Ids([id]);
        else
            Line(id.ToString(CultureInfo.InvariantCulture));
        return ExitCode.Done;
    }

    /// <summary>Asks in a terminal. In a script it stops, unless --yes was said.</summary>
    public bool IsSure(string question)
    {
        if (Has("yes"))
            return true;
        if (!io.CanAsk)
            throw new CommandProblem($"{question} Add --yes if you want that. Nothing was changed.", ExitCode.NeedsYes);
        return io.Ask(question);
    }

    /// <summary>What was said for the blanks of a snippet.</summary>
    public IReadOnlyDictionary<string, string> Answers()
    {
        var answers = new Dictionary<string, string>(StringComparer.CurrentCultureIgnoreCase);
        foreach (var part in Option("fill")?.Split(CommandLine.BetweenRepeated) ?? [])
        {
            int equals = part.IndexOf('=');
            if (equals < 1)
                throw new CommandProblem($"--fill needs a name and a text, like --fill Name=Anna, not \"{part}\".", ExitCode.NotUnderstood);
            answers[part[..equals].Trim()] = part[(equals + 1)..];
        }

        return answers;
    }

    // Copies

    /// <summary>What to type for this copy. A snippet by its name, because that says more than a number, if it can't be taken for something else.</summary>
    public static string NameOf(ClipEntry entry) =>
        entry is { IsSnippet: true, Title: { Length: > 0 } title } && title[0] != '-' && !title.Equals("newest", StringComparison.OrdinalIgnoreCase) && !long.TryParse(title, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _)
            ? title : entry.Id.ToString(CultureInfo.InvariantCulture);

    /// <summary>Those that were typed: numbers from the list, "newest", or the names of snippets.</summary>
    public List<ClipEntry> Copies(History history, int skip = 0)
    {
        if (words.Count <= skip)
            throw new CommandProblem("Which copy? Give a number from the list, or newest.", ExitCode.NotUnderstood);
        var found = new List<ClipEntry>();
        foreach (var word in words.Skip(skip))
        {
            var entry = word.Equals("newest", StringComparison.OrdinalIgnoreCase) ? history.Copies.MaxBy(one => one.Added)
                : long.TryParse(word, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long id) ? history.Find(id)
                : history.Entries.FirstOrDefault(one => one.IsSnippet && string.Equals(one.Title, word, StringComparison.CurrentCultureIgnoreCase));
            if (entry is null)
                throw new CommandProblem(word.Equals("newest", StringComparison.OrdinalIgnoreCase) ? "The history is empty." : $"There is no copy {word}.", ExitCode.Failed);
            if (!found.Contains(entry))
                found.Add(entry);
        }

        return found;
    }

    /// <summary>The text that was typed after the first words, or what is piped in.</summary>
    public string Text(int skip = 0)
    {
        if (words.Count > skip && !(words.Count == skip + 1 && words[skip] == "-"))
            return string.Join(' ', words.Skip(skip));
        var bytes = Input(skip);
        try
        {
            // The line end that echo and most others put after what they say is not part of it.
            string text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes).TrimStart('\uFEFF');
            return text.EndsWith("\r\n", StringComparison.Ordinal) ? text[..^2] : text.EndsWith('\n') ? text[..^1] : text;
        }
        catch (DecoderFallbackException)
        {
            throw new CommandProblem("What is piped in is no text in UTF-8.");
        }
    }

    public byte[] Input(int skip = 0)
    {
        if (!io.HasInput && words.Count <= skip)
            throw new CommandProblem("There is no text. Type one, or send it through a pipe.", ExitCode.NotUnderstood);
        return io.ReadInput(place.Settings.Current.LargestMegabytes * 1024L * 1024);
    }

    /// <summary>A changed text, as --change says.</summary>
    public string Changed(string text) => Option("change") is not { } how ? text : ChangeBy(how, text);

    public static string ChangeBy(string how, string text) =>
        (Transforms.Find(how) ?? throw new CommandProblem($"There is no change \"{how}\". There are: {string.Join(", ", Transforms.All.Select(one => one.Id))}", ExitCode.NotUnderstood)).Apply(text)
        ?? throw new CommandProblem("This text can't be changed that way.");

    // Files

    public string FullPath(string name) => Path.GetFullPath(name, io.Folder);

    /// <summary>Names with * and ? stand for all files that fit. Windows leaves that to each command.</summary>
    public IEnumerable<string> FilesOf(string name)
    {
        string path = FullPath(name);
        if (File.Exists(path) || Directory.Exists(path))
            return [path];
        string pattern = Path.GetFileName(path);
        if (pattern.AsSpan().ContainsAny('*', '?') && Path.GetDirectoryName(path) is { } folder && Directory.Exists(folder) && Directory.GetFileSystemEntries(folder, pattern) is { Length: > 0 } files)
            return files.Order(StringComparer.OrdinalIgnoreCase);
        throw new CommandProblem($"There is no file {name}.", ExitCode.Failed);
    }

    /// <summary>All or nothing: a file that is only half written never has the name.</summary>
    public void WriteFile(string name, ReadOnlySpan<byte> bytes)
    {
        string path = FullPath(name);
        if (Directory.Exists(path))
            throw new CommandProblem($"{name} is a folder. Give a file name.", ExitCode.NotUnderstood);
        if (!Directory.Exists(Path.GetDirectoryName(path)))
            throw new CommandProblem($"There is no folder {Path.GetDirectoryName(path)}.");
        if (File.Exists(path) && !IsSure($"Replace {path}?"))
            throw new CommandProblem("Nothing was changed.", ExitCode.NeedsYes);
        string temporary = path + ".oddclipboard-" + Guid.NewGuid().ToString("N")[..8];
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew))
                file.Write(bytes);
            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(temporary); }
            catch (Exception again) when (again is IOException or UnauthorizedAccessException) { }
            throw new CommandProblem(ex.Message);
        }
    }

    /// <summary>Those that were typed, and those of --files-from.</summary>
    public IReadOnlyList<string> FileNames()
    {
        if (Option("files-from") is not { } from)
            return words;
        string text = Encoding.UTF8.GetString(from == "-" ? io.ReadInput(16 << 20) : File.ReadAllBytes(FilesOf(from).First()));
        return [.. words, .. text.TrimStart('\uFEFF').Split('\n').Select(line => line.TrimEnd('\r')).Where(line => line.Length > 0)];
    }
}
