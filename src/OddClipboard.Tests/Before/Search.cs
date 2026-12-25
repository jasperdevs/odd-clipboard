using System.Numerics;

// How copies were found before that moved to Rust. The tests compare both, and the speed program measures both. The app
// does not have this.
namespace OddClipboard.Tests;

/// <summary>What search needs of one copy, worked out once: its text without capitals and accents, and its words.</summary>
internal sealed class SearchKey
{
    /// <summary>More words than this in one copy are not compared letter by letter. They are still found when typed right.</summary>
    private const int MostWords = 400;

    public SearchKey(ClipEntry entry)
    {
        Title = TextRules.Fold(entry.Title ?? "");
        Text = TextRules.Fold(entry.Text);
        Extra = TextRules.Fold(string.Join(' ', entry.PictureText, entry.SourceApp, entry.Group, Searcher.NumbersOf(entry.Text)));
        var words = new HashSet<string>(StringComparer.Ordinal);
        foreach (var part in (string[])[Title, Text, Extra])
        {
            int start = -1;
            for (int i = 0; i <= part.Length && words.Count < MostWords; i++)
            {
                bool inWord = i < part.Length && char.IsLetterOrDigit(part[i]);
                if (inWord && start < 0)
                    start = i;
                else if (!inWord && start >= 0)
                {
                    if (i - start is >= 3 and <= 40)
                        words.Add(part[start..i]);
                    start = -1;
                }
            }
        }

        Words = [.. words];
        Letters = new ulong[Words.Length];
        for (int i = 0; i < Words.Length; i++)
            Letters[i] = SearcherBefore.LettersOf(Words[i]);
    }

    public string Title { get; }
    public string Text { get; }
    public string Extra { get; }
    public string[] Words { get; }

    /// <summary>Which letters each word has, as bits: most words are ruled out by this alone.</summary>
    public ulong[] Letters { get; }
}

/// <summary>
/// Finds copies by what was typed. Every typed word has to be there, in any order. A word may have a typo: one from
/// four letters, two from eight, also while its end is still missing. Numbers have to be right. That is OddSnap's rule.
/// </summary>
internal static class SearcherBefore
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ClipEntry, SearchKey> Keys = [];
    private static SearchKey KeyOf(ClipEntry entry) => Keys.GetValue(entry, one => new SearchKey(one));

    public static List<SearchHit> Find(IReadOnlyList<ClipEntry> entries, string query)
    {
        var words = TextRules.Fold(query).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var hits = new List<SearchHit>();
        if (words.Length == 0)
            return hits;
        string phrase = string.Join(' ', words);
        var letters = words.Select(LettersOf).ToArray();
        for (int index = 0; index < entries.Count; index++)
        {
            int score = Score(KeyOf(entries[index]), phrase, words, letters);
            if (score > 0)
                // Among equally good ones the newest is first: the list is in that order already.
                hits.Add(new SearchHit(entries[index], score));
        }

        // A stable sort, so that order survives.
        return [.. hits.OrderByDescending(hit => hit.Score)];
    }

    private static int Score(SearchKey key, string phrase, string[] words, ulong[] letters)
    {
        if (words.Length > 1)
        {
            if (key.Title.Contains(phrase, StringComparison.Ordinal))
                return 100;
            if (key.Text.Contains(phrase, StringComparison.Ordinal))
                return 95;
        }

        int score = 100;
        for (int i = 0; i < words.Length; i++)
        {
            int word = ScoreWord(key, words[i], letters[i]);
            if (word == 0)
                return 0;
            score = Math.Min(score, word);
        }

        return score;
    }

    private static int ScoreWord(SearchKey key, string word, ulong letters)
    {
        int at = key.Title.IndexOf(word, StringComparison.Ordinal);
        if (at >= 0)
            return StartsWord(key.Title, at) ? 92 : 86;
        at = key.Text.IndexOf(word, StringComparison.Ordinal);
        if (at >= 0)
            return at == 0 ? 90 : StartsWord(key.Text, at) ? 84 : 76;
        if (key.Extra.Contains(word, StringComparison.Ordinal))
            return 60;

        int allowed = AllowedTypos(word);
        if (allowed == 0)
            return 0;
        int best = allowed + 1;
        for (int i = 0; i < key.Words.Length && best > 1; i++)
        {
            // A letter of the typed word that the other one lacks is a typo already.
            if (BitOperations.PopCount(letters & ~key.Letters[i]) > allowed || key.Words[i].Length < word.Length - allowed)
                continue;
            best = Math.Min(best, TypoDistance(word, key.Words[i], allowed, unfinished: true));
        }

        return best > allowed ? 0 : best == 1 ? 40 : 30;
    }

    private static bool StartsWord(string text, int at) => at == 0 || !char.IsLetterOrDigit(text[at - 1]);

    internal static int AllowedTypos(string word)
    {
        if (word.Length < 4)
            return 0;
        foreach (char letter in word)
            if (char.IsDigit(letter))
                return 0;
        return word.Length >= 8 ? 2 : 1;
    }

    internal static ulong LettersOf(string word)
    {
        ulong bits = 0;
        foreach (char letter in word)
            bits |= 1UL << (letter is >= 'a' and <= 'z' ? letter - 'a' : letter is >= '0' and <= '9' ? 26 + letter - '0' : 36 + letter % 28);
        return bits;
    }

    /// <summary>Letters added, left out, replaced or swapped with their neighbor. Stops counting past the limit.</summary>
    /// <param name="unfinished">Compare with the start of the second word, wherever it fits best.</param>
    internal static int TypoDistance(string a, string b, int limit, bool unfinished = false)
    {
        // Nothing after this can be part of the best start.
        if (unfinished && b.Length > a.Length + limit)
            b = b[..(a.Length + limit)];
        int width = b.Length + 1;
        Span<int> rows = width <= 128 ? stackalloc int[3 * width] : new int[3 * width];
        var beforePrevious = rows[..width];
        var previous = rows.Slice(width, width);
        var current = rows[(2 * width)..];
        for (int j = 0; j <= b.Length; j++)
            previous[j] = j;

        for (int i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            int best = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                int value = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + cost);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                    value = Math.Min(value, beforePrevious[j - 2] + 1);
                current[j] = value;
                best = Math.Min(best, value);
            }

            if (best > limit)
                return limit + 1;
            var spare = beforePrevious;
            beforePrevious = previous;
            previous = current;
            current = spare;
        }

        if (!unfinished)
            return previous[b.Length];
        int closest = previous[0];
        foreach (int value in previous)
            closest = Math.Min(closest, value);
        return closest;
    }
}
