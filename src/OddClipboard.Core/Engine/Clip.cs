using System.Text;

namespace OddClipboard;

/// <summary>What a copy mainly is. It decides the icon, the filter it is under and what can be done with it.</summary>
public enum ClipKind { Text = 0, Link = 1, Color = 2, Image = 3, Files = 4 }

/// <summary>
/// The forms something is on the clipboard in, by one name on every system. Each system's clipboard translates its own
/// names (CF_UNICODETEXT, public.utf8-plain-text, UTF8_STRING) to these and back, so a history can move between them.
/// </summary>
public static class ClipFormats
{
    /// <summary>UTF-8, without a byte order mark or an ending zero.</summary>
    public const string Text = "text/plain";

    /// <summary>UTF-8. Only what was copied, without the header Windows puts in front.</summary>
    public const string Html = "text/html";

    /// <summary>The page the HTML was copied from, UTF-8. Windows keeps it in that header.</summary>
    public const string HtmlSource = "text/x-source-url";

    public const string Rtf = "text/rtf";
    public const string Png = "image/png";

    /// <summary>One file:// address per line, UTF-8.</summary>
    public const string Files = "text/uri-list";

    /// <summary>A form only one system knows, kept as it was: "native:" and then the system and its name for it.</summary>
    public const string NativePrefix = "native:";

    public static string Native(string system, string name) => NativePrefix + system + ":" + name;
}

/// <summary>One form of a copy.</summary>
public sealed record ClipFormat(string Name, byte[] Data);

/// <summary>Everything that was copied at once: the same thing in each form the app offered.</summary>
public sealed class ClipContent
{
    public ClipContent(IEnumerable<ClipFormat> formats) => Formats = [.. formats.Where(format => format.Data.Length > 0)];

    public IReadOnlyList<ClipFormat> Formats { get; }

    /// <summary>A small PNG of its picture, when one was made on the way already.</summary>
    internal byte[]? Small { get; init; }

    public static ClipContent FromText(string text) => new([new ClipFormat(ClipFormats.Text, Encoding.UTF8.GetBytes(text))]);

    public static ClipContent FromFiles(IEnumerable<string> paths) =>
        new([new ClipFormat(ClipFormats.Files, Encoding.UTF8.GetBytes(string.Join("\n", paths.Select(FileLists.ToAddress))))]);

    public byte[]? Get(string name) => Formats.FirstOrDefault(format => format.Name == name)?.Data;
    public bool Has(string name) => Formats.Any(format => format.Name == name);

    public string? Text => Get(ClipFormats.Text) is { } data ? Encoding.UTF8.GetString(data) : null;
    public string? Html => Get(ClipFormats.Html) is { } data ? Encoding.UTF8.GetString(data) : null;
    public IReadOnlyList<string> Files => Get(ClipFormats.Files) is { } data ? FileLists.Parse(Encoding.UTF8.GetString(data)) : [];
    public long Size => Formats.Sum(format => (long)format.Data.Length);
    public bool IsEmpty => Formats.Count == 0;

    /// <summary>The same copy with other text, and without the forms that still hold the old text.</summary>
    public ClipContent WithText(string text) => new(
        Formats.Where(format => format.Name is not (ClipFormats.Text or ClipFormats.Html or ClipFormats.Rtf or ClipFormats.HtmlSource) && !format.Name.StartsWith(ClipFormats.NativePrefix, StringComparison.Ordinal))
            .Prepend(new ClipFormat(ClipFormats.Text, Encoding.UTF8.GetBytes(text))));

    /// <summary>Only the words: no fonts, colors or links.</summary>
    public ClipContent AsPlainText() => Files.Count > 0 ? FromText(string.Join(Environment.NewLine, Files)) : Text is { } text ? FromText(text) : this;
}

/// <summary>What a system's clipboard held at one moment, with what the system said about it.</summary>
public sealed class ClipSnapshot(ClipContent content)
{
    public ClipContent Content { get; } = content;

    /// <summary>The program that copied it, as the system names it: OddClipboard.exe, com.apple.Safari, firefox.</summary>
    public string? SourceApp { get; init; }

    /// <summary>The program said this must not be recorded. Password managers do.</summary>
    public bool IsSecret { get; init; }

    /// <summary>We put it there ourselves.</summary>
    public bool IsOwn { get; init; }

    /// <summary>It came from another device or through a remote desktop.</summary>
    public bool IsRemote { get; init; }

    /// <summary>Something was there that was too large to read. Nothing of it is in <see cref="Content"/>.</summary>
    public bool WasTooLarge { get; init; }

    /// <summary>It could not be read, for this reason. The clipboard goes on listening all the same.</summary>
    public Exception? Failure { get; init; }
}

/// <summary>What the list shows of a copy and what search looks through. The forms themselves stay on disk until it is pasted.</summary>
public sealed class ClipEntry
{
    public long Id { get; internal set; }
    public ClipKind Kind { get; internal set; }

    /// <summary>The words of it, cut off after <see cref="History.SearchableLength"/> letters.</summary>
    public string Text { get; internal set; } = "";

    /// <summary>Only the start of it is in <see cref="Text"/>. <see cref="History.WholeText"/> has the rest.</summary>
    public bool IsCut => Text.Length >= History.SearchableLength - 1;

    /// <summary>A name the user gave it. Snippets have one.</summary>
    public string? Title { get; internal set; }

    public string? Group { get; internal set; }
    public string? SourceApp { get; internal set; }

    /// <summary>The words that were read in a picture.</summary>
    public string? PictureText { get; internal set; }

    /// <summary>What a link was called where it was copied, when the browser said it.</summary>
    public string? PageTitle { get; internal set; }

    /// <summary>The shortcut that pastes a snippet, counted as in the settings. 0 is none.</summary>
    public uint KeyModifiers { get; internal set; }
    public uint Key { get; internal set; }

    /// <summary>Its place among the pinned ones, once the user moved one. The lowest is first.</summary>
    public int Rank { get; internal set; }

    /// <summary>Its name in the folder that several computers share, once it is there.</summary>
    internal string? Shared { get; set; }

    /// <summary>When the user last did something with it that the other computers should know.</summary>
    internal DateTime Modified { get; set; }

    public bool IsPinned { get; internal set; }
    public bool IsSnippet { get; internal set; }

    /// <summary>It looks like a password, a key, or a card number: shown hidden, never written to disk, and gone after a few minutes.</summary>
    public bool IsSensitive { get; internal set; }

    /// <summary>What the list is sorted by: when it was copied, or pasted since then.</summary>
    public DateTime Copied { get; internal set; }

    /// <summary>When it really was copied. Pasting does not change it.</summary>
    public DateTime Added { get; internal set; }

    /// <summary>The same for secrets, by a clock that nobody can set.</summary>
    internal long Ticks { get; set; } = Environment.TickCount64;
    public DateTime? LastPasted { get; internal set; }
    public int TimesPasted { get; internal set; }

    /// <summary>All its forms together, in bytes.</summary>
    public long Size { get; internal set; }

    public int Width { get; internal set; }
    public int Height { get; internal set; }

    /// <summary>The names of its forms, so the list can say "formatted" without reading them.</summary>
    public IReadOnlyList<string> Formats { get; internal set; } = [];

    public bool IsFormatted => Formats.Contains(ClipFormats.Html) || Formats.Contains(ClipFormats.Rtf);

    /// <summary>One line for the list.</summary>
    public string Line => _line ??= TextRules.OneLine(Title ?? (Kind == ClipKind.Image && Text.Length == 0 ? "" : Text), 240);
    private string? _line;

    /// <summary>Where search has it. Null when it was not searched since it changed.</summary>
    internal SearchPlace? Place { get; set; }
    internal sealed record SearchPlace(object Index, long Number);

    internal void Changed()
    {
        _line = null;
        Searcher.Forget(this);
    }
}

/// <summary>Lists of files, as clipboards pass them around.</summary>
public static class FileLists
{
    /// <summary>
    /// Not with the Uri of .NET, which does not take every path: not \\wsl$\, not \\?\C:\, and 100%41.txt comes back with
    /// another name.
    /// </summary>
    public static string ToAddress(string path)
    {
        if (path.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
            return path;
        static string Escape(string some, char separator) => string.Join('/', some.Split(separator).Select(Uri.EscapeDataString));
        if (path.StartsWith('/'))
            return "file://" + Escape(path, '/');
        if (path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] is '\\' or '/')
            return "file:///" + path[..2] + Escape(path[2..].Replace('/', '\\'), '\\');
        // On another computer, or something only this system knows. As it is, it finds its way back too.
        return path;
    }

    public static IReadOnlyList<string> Parse(string list)
    {
        var paths = new List<string>();
        foreach (var raw in list.Split('\n'))
        {
            var line = raw.Trim('\r', ' ', '\0');
            if (line.Length == 0 || line[0] == '#')
                continue;
            const string here = "file:///", local = "file://localhost/";
            if (line.StartsWith(here, StringComparison.OrdinalIgnoreCase) || line.StartsWith(local, StringComparison.OrdinalIgnoreCase))
            {
                var path = Uri.UnescapeDataString(line[(line.IndexOf('/', 7))..]);
                paths.Add(path.Length >= 3 && char.IsAsciiLetter(path[1]) && path[2] == ':' ? path[1..].Replace('/', '\\') : path);
            }
            else if (line.StartsWith("file:", StringComparison.OrdinalIgnoreCase) && Uri.TryCreate(line, UriKind.Absolute, out var address))
                paths.Add(address.LocalPath);
            else if (Path.IsPathRooted(line) || line.StartsWith(@"\\", StringComparison.Ordinal))
                paths.Add(line);
        }

        return paths;
    }
}
