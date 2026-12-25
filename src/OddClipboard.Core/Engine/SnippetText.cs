using System.Globalization;
using System.Text.RegularExpressions;

namespace OddClipboard;

/// <summary>Something a snippet asks for before it is pasted, such as a name.</summary>
public sealed record Blank(string Name, string Usual);

/// <summary>
/// What a snippet stands for when it is pasted: {date}, {time}, {clipboard}, and {ask:Name}. A date can be moved by days and
/// written in a form of one's own, as in {date+7:dd.MM.yyyy}, and a blank can have a usual answer, as in {ask:Name=Anna}.
/// </summary>
public static partial class SnippetText
{
    [GeneratedRegex(@"\{(?<what>date|time|clipboard|ask)(?<by>[+-]\d{1,5})?(?::(?<more>[^{}\r\n]*))?\}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Part();

    /// <summary>What it asks for, each once, in the order of the text.</summary>
    public static IReadOnlyList<Blank> Blanks(string snippet)
    {
        var found = new List<Blank>();
        foreach (Match part in Part().Matches(snippet))
        {
            if (Named(part) is not { } blank)
                continue;
            int at = found.FindIndex(one => one.Name.Equals(blank.Name, StringComparison.CurrentCultureIgnoreCase));
            if (at < 0)
                found.Add(blank);
            else if (found[at].Usual.Length == 0 && blank.Usual.Length > 0)
                found[at] = found[at] with { Usual = blank.Usual }; // said only the second time
        }

        return found;
    }

    private static Blank? Named(Match part)
    {
        if (!part.Groups["what"].ValueSpan.Equals("ask", StringComparison.OrdinalIgnoreCase) || part.Groups["by"].Success)
            return null;
        string more = part.Groups["more"].Value;
        int equals = more.IndexOf('=');
        string name = (equals < 0 ? more : more[..equals]).Trim();
        return name.Length == 0 ? null : new Blank(name, equals < 0 ? "" : more[(equals + 1)..].Trim());
    }

    public static bool NeedsClipboard(string snippet) => snippet.Contains("{clipboard}", StringComparison.OrdinalIgnoreCase);

    /// <param name="answers">What was filled in, by the names of the blanks. One without an answer gets its usual one.</param>
    public static string FillIn(string snippet, DateTime now, string? clipboard, IReadOnlyDictionary<string, string>? answers = null)
    {
        if (!snippet.Contains('{'))
            return snippet;
        var usual = Blanks(snippet);
        // In one go, so that what someone filled in, or had on the clipboard, is never filled in again.
        return Part().Replace(snippet, part =>
        {
            string what = part.Groups["what"].Value.ToLowerInvariant();
            int by = part.Groups["by"].Success ? int.Parse(part.Groups["by"].ValueSpan, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture) : 0;
            string? form = part.Groups["more"] is { Success: true, Value: { } more } && more.Trim().Length > 0 ? more.Trim() : null;
            switch (what)
            {
                case "date": return Written(() => now.AddDays(by), form ?? "d") ?? part.Value;
                case "time": return Written(() => now.AddMinutes(by), form ?? "t") ?? part.Value;
                case "clipboard" when by == 0 && form is null: return clipboard ?? "";
                case "ask" when Named(part) is { } blank:
                    var answer = answers?.FirstOrDefault(one => one.Key.Equals(blank.Name, StringComparison.CurrentCultureIgnoreCase));
                    return answer?.Value ?? usual.First(one => one.Name.Equals(blank.Name, StringComparison.CurrentCultureIgnoreCase)).Usual;
                default: return part.Value;
            }
        });
    }

    /// <summary>Null when the form is none, or the date is out of this world. Then the text stays as it was written.</summary>
    private static string? Written(Func<DateTime> when, string form)
    {
        try
        {
            // One letter is a form of its own to .NET, and "d" would not be the day.
            return when().ToString(form is "d" or "t" ? form : form.Length == 1 ? "%" + form : form, CultureInfo.CurrentCulture);
        }
        catch (Exception ex) when (ex is FormatException or ArgumentOutOfRangeException)
        {
            return null;
        }
    }
}
