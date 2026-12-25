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
        new("trim", "Trim spaces", Trim),
        new("oneline", "Join into one line", text => TextRules.OneLine(text, int.MaxValue)),
        new("cleanlinks", "Remove tracking from links", CleanLinks),
        new("json", "Tidy JSON", TidyJson),
    ];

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

    /// <summary>What a snippet stands for when it is pasted: {date}, {time} and {clipboard}.</summary>
    public static string FillIn(string snippet, DateTime now, string? clipboard) =>
        !snippet.Contains('{') ? snippet : snippet
            .Replace("{date}", now.ToString("d", CultureInfo.CurrentCulture), StringComparison.OrdinalIgnoreCase)
            .Replace("{time}", now.ToString("t", CultureInfo.CurrentCulture), StringComparison.OrdinalIgnoreCase)
            .Replace("{clipboard}", clipboard ?? "", StringComparison.OrdinalIgnoreCase);
}
