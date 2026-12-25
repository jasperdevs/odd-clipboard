using System.Text.RegularExpressions;
using Odd.Core;

namespace OddClipboard;

/// <summary>A copy that was found, and how well it fits.</summary>
public readonly record struct SearchHit(ClipEntry Entry, int Score);

/// <summary>
/// Finds copies by what was typed, also with typos. The work is done in Rust, in core/engine/src/search.rs, which keeps
/// what it needs of each copy until <see cref="Rest"/>.
/// </summary>
public static partial class Searcher
{
    private static readonly Lock Gate = new();
    private static Kept? _index;
    private static long _last;

    /// <summary>So much of one text is searched, and of all long ones together. A book has about 500,000 letters.</summary>
    internal const int MostLetters = 10_000_000, MostLettersTogether = 40_000_000;

    /// <summary>The ones that fit, the best first. Among equally good ones the order stays as it was.</summary>
    /// <param name="history">Where the rest of long texts is. Without it only their start is searched.</param>
    public static List<SearchHit> Find(IReadOnlyList<ClipEntry> entries, string query, History? history = null)
    {
        if (entries.Count == 0 || string.IsNullOrWhiteSpace(query))
            return [];
        if (PatternOf(query) is { } pattern)
            return ByPattern(entries, pattern, history);
        var whole = history is null ? [] : ReadLong(entries, history); // before the lock, because the history has one of its own
        lock (Gate)
        {
            _index ??= new Kept(Engine.Run("search_open", null, (ref Answer answer) => answer.Number()), "search_close");
            var unknown = new List<ClipEntry>();
            foreach (var entry in entries)
                if (entry.Place is not { } place || place.Index != _index)
                {
                    entry.Place = new ClipEntry.SearchPlace(_index, ++_last);
                    unknown.Add(entry);
                }

            var ask = new Ask().Kept(_index).Text(query)
                .List(unknown, (ask, entry) => ask.Number(entry.Place!.Number).Text(entry.Title ?? "").Text(whole.GetValueOrDefault(entry) ?? entry.Text).Text(string.Join(' ', entry.PictureText, entry.PageTitle, entry.SourceApp, entry.Group, NumbersOf(entry.Text))))
                .List(entries, (ask, entry) => ask.Number(entry.Place?.Number ?? 0));
            try
            {
                return Engine.Run("search_find", ask, (ref Answer answer) =>
                {
                    var hits = new List<SearchHit>(answer.Count());
                    for (int i = hits.Capacity; i > 0; i--)
                        hits.Add(new SearchHit(entries[(int)answer.Number()], (int)answer.Number()));
                    return hits;
                });
            }
            catch
            {
                Close(); // the new ones may not be in it
                throw;
            }
        }
    }

    /// <summary>The numbers of a text without what stands between their digits, so that 1249 finds 1.249,00 and a phone number is found however it is written.</summary>
    internal static string NumbersOf(string text)
    {
        var found = new System.Text.StringBuilder();
        foreach (Match match in Spaced().Matches(text))
        {
            if (match.Length > 32 || found.Length > 2000)
                continue;
            found.Append(' ');
            foreach (char letter in match.ValueSpan)
                if (char.IsAsciiDigit(letter))
                    found.Append(letter);
        }

        return found.ToString();
    }

    [GeneratedRegex(@"[0-9]+(?:[ .,\-/()\u00A0\u202F']{1,2}[0-9]+)+", RegexOptions.CultureInvariant)]
    private static partial Regex Spaced();

    /// <summary>All of the texts that the list has only the start of, unless they were searched before.</summary>
    private static Dictionary<ClipEntry, string> ReadLong(IReadOnlyList<ClipEntry> entries, History history)
    {
        var whole = new Dictionary<ClipEntry, string>(ReferenceEqualityComparer.Instance);
        object? index = _index;
        int left = MostLettersTogether;
        foreach (var entry in entries)
            if (entry.IsCut && left > 0 && (entry.Place is not { } place || place.Index != index))
            {
                string text = history.WholeText(entry);
                whole[entry] = text = text.Length > MostLetters ? text[..MostLetters] : text;
                left -= text.Length;
            }

        return whole;
    }

    /// <summary>What is written between two slashes is a regular expression. Null when it is none, and then it is searched as it is.</summary>
    public static Regex? PatternOf(string query)
    {
        query = query.Trim();
        if (query.Length < 3 || query[0] != '/' || query[^1] != '/')
            return null;
        try
        {
            return new Regex(query[1..^1], RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static List<SearchHit> ByPattern(IReadOnlyList<ClipEntry> entries, Regex pattern, History? history)
    {
        var hits = new List<SearchHit>();
        // Together it may take as long as people wait, and not that long for each of thousands of copies.
        var time = System.Diagnostics.Stopwatch.StartNew();
        foreach (var entry in entries)
        {
            if (time.Elapsed.TotalSeconds > 3)
                break;
            try
            {
                if (pattern.IsMatch(entry.IsCut && history is not null ? history.WholeText(entry) : entry.Text) || entry.Title is { } title && pattern.IsMatch(title) || entry.PictureText is { } words && pattern.IsMatch(words))
                    hits.Add(new SearchHit(entry, 1));
            }
            catch (RegexMatchTimeoutException)
            {
                // This one can't be searched like that.
            }
        }

        return hits;
    }

    /// <summary>It was changed or deleted: its words must not stay in memory.</summary>
    internal static void Forget(ClipEntry entry)
    {
        if (entry.Place is null)
            return;
        lock (Gate)
        {
            if (entry.Place is { } place && place.Index == _index)
                Engine.Run("search_forget", new Ask().Kept(_index).Count(1).Number(place.Number));
            entry.Place = null;
        }
    }

    /// <summary>Lets go of everything. The next search makes it again, which takes a moment for ten thousand copies.</summary>
    public static void Rest()
    {
        lock (Gate)
            Close();
    }

    private static void Close()
    {
        _index?.Dispose();
        _index = null;
    }
}
