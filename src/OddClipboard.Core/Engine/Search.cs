using System.Text.RegularExpressions;
using Odd.Core;

namespace OddClipboard;

/// <summary>A copy that was found, and how well it fits.</summary>
public readonly record struct SearchHit(ClipEntry Entry, int Score);

/// <summary>
/// Finds copies by what was typed, also with typos. The work is done in Rust, in core/engine/src/search.rs, which keeps
/// what it needs of each copy until <see cref="Rest"/>.
/// </summary>
public static class Searcher
{
    private static readonly Lock Gate = new();
    private static Kept? _index;
    private static long _last;

    /// <summary>The ones that fit, the best first. Among equally good ones the order stays as it was.</summary>
    public static List<SearchHit> Find(IReadOnlyList<ClipEntry> entries, string query)
    {
        if (entries.Count == 0 || string.IsNullOrWhiteSpace(query))
            return [];
        if (PatternOf(query) is { } pattern)
            return ByPattern(entries, pattern);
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
                .List(unknown, (ask, entry) => ask.Number(entry.Place!.Number).Text(entry.Title ?? "").Text(entry.Text).Text(string.Join(' ', entry.PictureText, entry.PageTitle, entry.SourceApp, entry.Group)))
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

    private static List<SearchHit> ByPattern(IReadOnlyList<ClipEntry> entries, Regex pattern)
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
                if (pattern.IsMatch(entry.Text) || entry.Title is { } title && pattern.IsMatch(title) || entry.PictureText is { } words && pattern.IsMatch(words))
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
