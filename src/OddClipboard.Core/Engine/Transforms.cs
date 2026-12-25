using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OddClipboard;

/// <summary>A simple change to text on its way out. The names are what the menu shows.</summary>
public sealed record Transform(string Id, string Name, Func<string, string?> Apply)
{
    /// <summary>Whether it would change this text at all. The menu leaves out the ones that would not.</summary>
    public bool Changes(string text) => Apply(text) is { } result && result != text;
}

public static partial class Transforms
{
    public static IReadOnlyList<Transform> All { get; } =
    [
        new("upper", "UPPERCASE", text => text.ToUpper(CultureInfo.CurrentCulture)),
        new("lower", "lowercase", text => text.ToLower(CultureInfo.CurrentCulture)),
        new("title", "Capitalize Each Word", TitleCase),
        new("sentence", "Capitalize sentences", SentenceCase),
        new("camel", "camelCase", text => Joined(text, "", (word, first) => first ? word.ToLowerInvariant() : char.ToUpperInvariant(word[0]) + word[1..].ToLowerInvariant())),
        new("snake", "snake_case", text => Joined(text, "_", (word, _) => word.ToLowerInvariant())),
        new("dashes", "with-dashes", text => Joined(text, "-", (word, _) => word.ToLowerInvariant())),
        new("trim", "Trim spaces", Trim),
        new("oneline", "Join into one line", text => TextRules.OneLine(text, int.MaxValue)),
        new("sort", "Sort lines", text => Lines(text, lines => lines.Order(StringComparer.CurrentCultureIgnoreCase))),
        new("unique", "Remove double lines", text => Lines(text, lines => lines.Distinct())),
        new("noempty", "Remove empty lines", text => Lines(text, lines => lines.Where(line => !string.IsNullOrWhiteSpace(line)))),
        new("cleanlinks", "Remove tracking from links", CleanLinks),
        new("decode", "Decode a link", Decode),
        new("slashes", "Turn slashes around", text => text.Contains('\\') ? text.Replace('\\', '/') : text.Contains('/') && !text.Contains("://", StringComparison.Ordinal) ? text.Replace('/', '\\') : null),
        new("json", "Tidy JSON", TidyJson),
        new("hex", "Color as HEX", text => ColorAs(text, "hex")),
        new("rgb", "Color as RGB", text => ColorAs(text, "rgb")),
        new("hsl", "Color as HSL", text => ColorAs(text, "hsl")),
    ];

    /// <summary>The last line may have no end, and must not get glued to another one.</summary>
    private static string? Lines(string text, Func<IEnumerable<string>, IEnumerable<string>> change)
    {
        if (!text.Contains('\n'))
            return null;
        string ending = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n", same = text.ReplaceLineEndings("\n");
        bool ends = same.EndsWith('\n');
        return string.Join(ending, change((ends ? same[..^1] : same).Split('\n'))) + (ends ? ending : "");
    }

    /// <summary>One name out of a few words, for files and programs. Null for more than a line, or a whole sentence.</summary>
    private static string? Joined(string text, string between, Func<string, bool, string> write)
    {
        if (text.Trim() is not { Length: > 0 and <= 120 } line || line.Contains('\n'))
            return null;
        var words = Regex.Matches(TextRules.Fold(Regex.Replace(line, @"(?<=\p{Ll}|\d)(?=\p{Lu})", " ")), @"[\p{L}\p{N}]+").Select(match => match.Value).ToArray();
        return words.Length == 0 ? null : string.Join(between, words.Select((word, at) => write(word, at == 0)));
    }

    /// <summary>What is written in capitals gets small first. Otherwise names keep theirs.</summary>
    private static string SentenceCase(string text)
    {
        if (!text.Any(char.IsLower))
            text = text.ToLower(CultureInfo.CurrentCulture);
        var result = new StringBuilder(text.Length);
        bool start = true;
        for (int i = 0; i < text.Length; i++)
        {
            char letter = text[i];
            result.Append(start && char.IsLetter(letter) ? char.ToUpper(letter, CultureInfo.CurrentCulture) : letter);
            if (char.IsLetterOrDigit(letter))
                start = false;
            else if (letter == '\n' || letter is '.' or '!' or '?' or '…' && i + 1 < text.Length && char.IsWhiteSpace(text[i + 1]))
                start = true;
        }

        return result.ToString();
    }

    /// <summary>"%20" and the others as the letters they stand for. Null when there are none.</summary>
    private static string? Decode(string text)
    {
        if (!Regex.IsMatch(text, "%[0-9a-fA-F]{2}"))
            return null;
        string read = Uri.UnescapeDataString(text);
        return read.Contains('\uFFFD') ? null : read;
    }

    public static string? ColorAs(string text, string form)
    {
        if (!TextRules.TryReadColor(text, out var color))
            return null;
        var (r, g, b, a) = color;
        string alpha = Math.Round(a / 255.0, 2).ToString(CultureInfo.InvariantCulture);
        if (form == "hex")
            return a == 255 ? $"#{r:X2}{g:X2}{b:X2}" : $"#{r:X2}{g:X2}{b:X2}{a:X2}";
        if (form == "rgb")
            return a == 255 ? $"rgb({r}, {g}, {b})" : $"rgba({r}, {g}, {b}, {alpha})";
        double red = r / 255.0, green = g / 255.0, blue = b / 255.0, most = Math.Max(red, Math.Max(green, blue)), least = Math.Min(red, Math.Min(green, blue)), light = (most + least) / 2, range = most - least;
        double hue = range == 0 ? 0 : most == red ? (green - blue) / range % 6 : most == green ? (blue - red) / range + 2 : (red - green) / range + 4;
        double saturation = range == 0 ? 0 : range / (1 - Math.Abs(2 * light - 1));
        string some = $"{(Math.Round(hue * 60) + 360) % 360:0}, {Math.Round(saturation * 100):0}%, {Math.Round(light * 100):0}%";
        return a == 255 ? $"hsl({some})" : $"hsla({some}, {alpha})";
    }

    public static Transform? Find(string id) => All.FirstOrDefault(transform => transform.Id == id);

    private static string TitleCase(string text)
    {
        var result = new StringBuilder(text.Length);
        bool start = true;
        foreach (char letter in text)
        {
            bool isLetter = char.IsLetter(letter);
            result.Append(isLetter && start ? char.ToUpper(letter, CultureInfo.CurrentCulture) : isLetter ? char.ToLower(letter, CultureInfo.CurrentCulture) : letter);
            // "don't" and "3rd" stay one word.
            start = !isLetter && letter is not ('\'' or '’') && !char.IsDigit(letter);
        }

        return result.ToString();
    }

    /// <summary>No space at either end of the text or at the end of a line, and no empty lines around it.</summary>
    private static string Trim(string text)
    {
        string ending = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        return string.Join(ending, text.ReplaceLineEndings("\n").Split('\n').Select(line => line.TrimEnd())).Trim();
    }

    private static readonly JsonSerializerOptions Tidy = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Null when it is not JSON.</summary>
    private static string? TidyJson(string text)
    {
        var trimmed = text.AsSpan().Trim();
        if (trimmed.Length < 2 || trimmed[0] is not ('{' or '['))
            return null;
        try
        {
            using var document = JsonDocument.Parse(text, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            return JsonSerializer.Serialize(document.RootElement, Tidy).ReplaceLineEndings(Environment.NewLine);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    [GeneratedRegex(@"https?://[^\s<>""')\]]+", RegexOptions.IgnoreCase)]
    private static partial Regex Link();

    /// <summary>What only tells a site where a visitor came from. A page is the same without them.</summary>
    private static readonly HashSet<string> TrackingNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "fbclid", "gclid", "gclsrc", "dclid", "gbraid", "wbraid", "msclkid", "yclid", "twclid", "ttclid", "li_fat_id", "igshid", "igsh",
        "mc_cid", "mc_eid", "_hsenc", "_hsmi", "hsctatracking", "mkt_tok", "oly_anon_id", "oly_enc_id", "vero_id", "vero_conv",
        "s_cid", "_openstat", "wickedid", "rb_clickid", "srsltid", "si", "ref_src", "ref_url", "cmpid", "campaign_id", "ad_id", "adset_id",
        "__s", "_ga", "_gl", "ga_source", "ga_medium", "ga_campaign", "ga_content", "ga_term", "spm", "scm", "share_id", "share_source",
    };

    private static bool IsTracking(string name) =>
        name.StartsWith("utm_", StringComparison.OrdinalIgnoreCase) || name.StartsWith("pk_", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("mtm_", StringComparison.OrdinalIgnoreCase) || name.StartsWith("hsa_", StringComparison.OrdinalIgnoreCase) ||
        TrackingNames.Contains(name);

    public static string CleanLinks(string text) => Link().Replace(text, match => CleanLink(match.Value));

    internal static string CleanLink(string link)
    {
        int question = link.IndexOf('?');
        if (question < 0)
            return link;
        int hash = link.IndexOf('#', question);
        string query = hash < 0 ? link[(question + 1)..] : link[(question + 1)..hash], rest = hash < 0 ? "" : link[hash..];
        // A sentence often ends right after a link.
        string tail = "";
        if (rest.Length == 0)
        {
            int end = query.Length;
            while (end > 0 && query[end - 1] is '.' or ',' or ';' or '!' or ':')
                end--;
            tail = query[end..];
            query = query[..end];
        }

        // "si" only means the share on YouTube and Spotify. Elsewhere it may be what the page is about.
        bool sharesWithSi = Regex.IsMatch(link, @"^https?://([a-z0-9-]+\.)*(youtube\.com|youtu\.be|spotify\.com)/", RegexOptions.IgnoreCase);
        var kept = query.Split('&', StringSplitOptions.RemoveEmptyEntries).Where(part =>
        {
            string name = part.Split('=')[0];
            return !(IsTracking(name) && (sharesWithSi || !name.Equals("si", StringComparison.OrdinalIgnoreCase)));
        }).ToArray();
        return link[..question] + (kept.Length > 0 ? "?" + string.Join('&', kept) : "") + tail + rest;
    }
}
