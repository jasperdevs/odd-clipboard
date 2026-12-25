using System.Globalization;
using System.Text;
using OddClipboard;
using OddClipboard.Platform;

namespace OddClipboard.Cli;

internal static class Program
{
    private const string Help = """
        oddclipboard-cli: look into the history of OddClipboard from a terminal. It never changes it.

          list [number]              the newest copies, 20 if you don't say
          search <words>             finds copies as the app does, with typing mistakes and words in pictures
          snippets                   your snippets
          get <id>                   the text of a copy, or the paths of its files
          get <id> --save <file>     the picture, or the text, as a file. Never overwrites one
          change <how> [text]        changes a text: upper, lower, title, trim, oneline, cleanlinks, json
          secret [text]              says whether a text looks like a key or a card number

        Without a text, change and secret read what is piped in.
        --folder <folder>            another data folder, such as the one of a portable copy
        """;

    private static int Main(string[] arguments)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        Console.InputEncoding = new UTF8Encoding(false);
        return Run(arguments, Console.In, Console.Out, Console.Error);
    }

    internal static int Run(string[] arguments, TextReader input, TextWriter output, TextWriter problems, IKeyStore? keys = null)
    {
        var words = arguments.ToList();
        string? Option(string name)
        {
            int at = words.IndexOf(name);
            if (at < 0 || at + 1 >= words.Count)
                return null;
            string value = words[at + 1];
            words.RemoveRange(at, 2);
            return value;
        }

        string folder = Option("--folder") ?? Environment.GetEnvironmentVariable("ODDCLIPBOARD_DATA") ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "OddClipboard");
        string? save = Option("--save");
        string command = words.Count > 0 ? words[0] : "help";
        string rest = string.Join(' ', words.Skip(1));

        switch (command)
        {
            case "help" or "--help" or "-h":
                output.WriteLine(Help);
                return 0;
            case "change":
                if (words.Count < 2 || Transforms.Find(words[1]) is not { } transform)
                    return Problem("Say how: " + string.Join(", ", Transforms.All.Select(one => one.Id)));
                if (transform.Apply(words.Count > 2 ? string.Join(' ', words.Skip(2)) : input.ReadToEnd()) is not { } changed)
                    return Problem("This text can't be changed that way.");
                output.WriteLine(changed);
                return 0;
            case "secret":
                var kind = SecretFinder.Find(words.Count > 1 ? rest : input.ReadToEnd().Trim());
                output.WriteLine(kind switch { SecretKind.CardNumber => "card number", SecretKind.PrivateKey => "private key", SecretKind.AccessKey => "access key", _ => "no" });
                return 0;
            case "list" or "search" or "snippets" or "get":
                break;
            default:
                return Problem($"There is no command {command}. See oddclipboard-cli help.");
        }

        using var history = History.OpenToRead(folder, keys ?? Systems.OpenKeyStore(folder));
        if (history is null)
            return Problem($"There is no history to read in {folder}.");
        switch (command)
        {
            case "list":
                int count = 20;
                if (words.Count > 1 && !(int.TryParse(words[1], NumberStyles.None, CultureInfo.InvariantCulture, out count) && count > 0))
                    return Problem("Say how many as a number.");
                List(history.Copies.Take(count));
                return 0;
            case "snippets":
                List(history.Entries.Where(entry => entry.IsSnippet));
                return 0;
            case "search":
                List(Searcher.Find(history.Entries, rest).Take(50).Select(hit => hit.Entry));
                return 0;
        }

        if (words.Count < 2 || !long.TryParse(words[1], NumberStyles.None, CultureInfo.InvariantCulture, out long id) || history.Find(id) is not { } wanted || history.Load(id) is not { } content)
            return Problem("There is no copy with that number. See list.");
        var picture = content.Get(ClipFormats.Png);
        string? text = content.Text ?? (content.Files.Count > 0 ? string.Join(Environment.NewLine, content.Files) : null);
        if (save is null)
        {
            if (text is null)
                return Problem($"This is a picture, {wanted.Width} × {wanted.Height}. Use --save picture.png.");
            output.WriteLine(text);
            return 0;
        }

        try
        {
            using var file = new FileStream(save, FileMode.CreateNew);
            file.Write(wanted.Kind == ClipKind.Image && picture is not null ? picture : Encoding.UTF8.GetBytes(text ?? ""));
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Problem(ex.Message);
        }

        void List(IEnumerable<ClipEntry> entries)
        {
            foreach (var entry in entries)
                output.WriteLine($"{entry.Id,6}  {entry.Copied.ToLocalTime():yyyy-MM-dd HH:mm}  {(entry.IsPinned ? "*" : " ")} {(entry.Kind == ClipKind.Image ? $"[{entry.Width} × {entry.Height}] {entry.PictureText}" : TextRules.OneLine(entry.Line, 100)).TrimEnd()}");
        }

        int Problem(string words)
        {
            problems.WriteLine(words);
            return 1;
        }
    }
}
