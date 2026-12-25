using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace OddClipboard;

/// <summary>What a piece of text is, and how it is shown on one line.</summary>
public static partial class TextRules
{
    [GeneratedRegex(@"^(https?|ftp|file|mailto):[^\s]+$", RegexOptions.IgnoreCase)]
    private static partial Regex Address();

    [GeneratedRegex(@"^www\.[^\s.]+\.[^\s]+$", RegexOptions.IgnoreCase)]
    private static partial Regex BareAddress();

    [GeneratedRegex(@"^#(?:[0-9a-f]{3,4}|[0-9a-f]{6}|[0-9a-f]{8})$", RegexOptions.IgnoreCase)]
    private static partial Regex HexColor();

    [GeneratedRegex(@"^(rgb|hsl)a?\(\s*(-?[\d.]+)(deg|%)?\s*[, ]\s*(-?[\d.]+)%?\s*[, ]\s*(-?[\d.]+)%?\s*(?:[,/]\s*([\d.]+%?)\s*)?\)$", RegexOptions.IgnoreCase)]
    private static partial Regex FunctionColor();

    public static ClipKind KindOf(ClipContent content)
    {
        if (content.Files.Count > 0)
            return ClipKind.Files;
        var text = content.Text;
        if (string.IsNullOrWhiteSpace(text))
            return content.Has(ClipFormats.Png) ? ClipKind.Image : ClipKind.Text;
        // A cell copied from a spreadsheet is a picture too, but it was the text that was meant.
        var trimmed = text.Trim();
        if (trimmed.Length <= 2048 && IsLink(trimmed))
            return ClipKind.Link;
        if (trimmed.Length <= 64 && TryReadColor(trimmed, out _))
            return ClipKind.Color;
        return ClipKind.Text;
    }

    /// <summary>The address to open for a link that was copied, or null. Only the web: file: and others could start programs.</summary>
    public static string? WebAddress(string text)
    {
        text = text.Trim();
        if (!text.Contains("://", StringComparison.Ordinal))
            text = "https://" + text;
        return Uri.TryCreate(text, UriKind.Absolute, out var address) && (address.Scheme is "http" or "https") ? address.AbsoluteUri : null;
    }

    public static bool IsLink(string text) => Address().IsMatch(text) || BareAddress().IsMatch(text);

    /// <summary>#rgb, #rrggbb, #rrggbbaa, rgb() and hsl(), as they are written in CSS.</summary>
    public static bool TryReadColor(string text, out (byte R, byte G, byte B, byte A) color)
    {
        color = default;
        text = text.Trim();
        if (HexColor().IsMatch(text))
        {
            var hex = text[1..];
            if (hex.Length <= 4)
                hex = string.Concat(hex.Select(letter => $"{letter}{letter}"));
            byte At(int index) => byte.Parse(hex.AsSpan(index, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            color = (At(0), At(2), At(4), hex.Length == 8 ? At(6) : (byte)255);
            return true;
        }

        if (FunctionColor().Match(text) is not { Success: true } match)
            return false;
        static double Number(Group group) => double.TryParse(group.Value.TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : double.NaN;
        double a = Number(match.Groups[2]), b = Number(match.Groups[4]), c = Number(match.Groups[5]);
        if (double.IsNaN(a) || double.IsNaN(b) || double.IsNaN(c))
            return false;
        double alpha = match.Groups[6].Success ? Number(match.Groups[6]) / (match.Groups[6].Value.EndsWith('%') ? 100 : 1) : 1;
        static byte Byte(double value) => (byte)Math.Clamp(Math.Round(value), 0, 255);
        if (match.Groups[1].Value.Equals("rgb", StringComparison.OrdinalIgnoreCase))
        {
            if (a > 255 || b > 255 || c > 255 || a < 0 || b < 0 || c < 0)
                return false;
            color = (Byte(a), Byte(b), Byte(c), Byte(alpha * 255));
            return true;
        }

        if (b > 100 || c > 100 || b < 0 || c < 0)
            return false;
        double hue = ((a % 360) + 360) % 360 / 360, saturation = b / 100, light = c / 100;
        double q = light < 0.5 ? light * (1 + saturation) : light + saturation - light * saturation, p = 2 * light - q;
        double Channel(double t)
        {
            t = (t % 1 + 1) % 1;
            return t < 1d / 6 ? p + (q - p) * 6 * t : t < 0.5 ? q : t < 2d / 3 ? p + (q - p) * (2d / 3 - t) * 6 : p;
        }

        color = (Byte(Channel(hue + 1d / 3) * 255), Byte(Channel(hue) * 255), Byte(Channel(hue - 1d / 3) * 255), Byte(alpha * 255));
        return true;
    }

    /// <summary>The start of a text on one line: line breaks and runs of spaces become one space.</summary>
    public static string OneLine(string text, int limit) => OneLineOf(text, limit);

    /// <summary>Where the words of a search are in a text, so that they can be marked. Accents and capitals don't count.</summary>
    public static IReadOnlyList<(int Start, int Length)> Places(string text, string query)
    {
        var places = new List<(int Start, int Length)>();
        if (Searcher.PatternOf(query) is { } pattern)
        {
            try
            {
                foreach (System.Text.RegularExpressions.Match match in pattern.Matches(text))
                    if (match.Length > 0 && places.Count < 50)
                        places.Add((match.Index, match.Length));
            }
            catch (System.Text.RegularExpressions.RegexMatchTimeoutException)
            {
                // Then nothing is marked.
            }

            return places;
        }

        var compare = System.Globalization.CultureInfo.InvariantCulture.CompareInfo;
        foreach (var word in query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Distinct().Take(8))
        {
            int before = places.Count;
            for (int at = 0; at < text.Length && places.Count - before < 50;)
            {
                int found = compare.IndexOf(text.AsSpan(at), word, System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace, out int length);
                if (found < 0 || length == 0)
                    break;
                places.Add((at + found, length));
                at += found + length;
            }

            if (places.Count == before)
                AddAlmost(text, word, places);
        }

        // Two words can be in the same place, and each letter is marked once.
        var clean = new List<(int Start, int Length)>();
        foreach (var (start, length) in places.OrderBy(place => place.Start))
            if (clean.Count == 0 || start >= clean[^1].Start + clean[^1].Length)
                clean.Add((start, length));
            else if (start + length > clean[^1].Start + clean[^1].Length)
                clean[^1] = (clean[^1].Start, start + length - clean[^1].Start);
        return clean;
    }

    /// <summary>The words that the search takes for this one when it has a typo: one from 4 letters on, two from 8 on, none with a number in it.</summary>
    private static void AddAlmost(string text, string word, List<(int Start, int Length)> places)
    {
        word = Fold(word);
        int allowed = word.Any(char.IsDigit) ? 0 : word.Length >= 8 ? 2 : word.Length >= 4 ? 1 : 0;
        if (allowed == 0)
            return;
        int best = allowed;
        var found = new List<(int Start, int Length)>();
        for (int at = 0; at < text.Length;)
        {
            if (!char.IsLetterOrDigit(text[at]))
            {
                at++;
                continue;
            }

            int start = at;
            while (at < text.Length && char.IsLetterOrDigit(text[at]))
                at++;
            if (at - start < word.Length - allowed || Distance(word, Fold(text[start..Math.Min(at, start + word.Length + allowed)])) is var distance && distance > best)
                continue;
            if (distance < best)
                found.Clear();
            best = distance;
            if (found.Count < 50)
                found.Add((start, at - start));
        }

        places.AddRange(found);
    }

    /// <summary>How many letters are wrong, missing, too many, or swapped, compared with the start of the other word that fits best.</summary>
    private static int Distance(string typed, string word)
    {
        var (older, last, now) = (new int[word.Length + 1], new int[word.Length + 1], new int[word.Length + 1]);
        for (int j = 0; j <= word.Length; j++)
            last[j] = j;
        for (int i = 1; i <= typed.Length; i++)
        {
            now[0] = i;
            for (int j = 1; j <= word.Length; j++)
            {
                now[j] = Math.Min(Math.Min(now[j - 1], last[j]) + 1, last[j - 1] + (typed[i - 1] == word[j - 1] ? 0 : 1));
                if (i > 1 && j > 1 && typed[i - 1] == word[j - 2] && typed[i - 2] == word[j - 1])
                    now[j] = Math.Min(now[j], older[j - 2] + 1);
            }

            (older, last, now) = (last, now, older);
        }

        return last.Min();
    }

    /// <summary>
    /// Where a text shows best why it was found: where the words are next to each other, or else the one that is there the
    /// fewest times. Null when none is in it.
    /// </summary>
    /// <param name="hasAll">Whether all words are in it.</param>
    public static int? PlaceOf(string text, string query, out bool hasAll)
    {
        hasAll = true;
        var words = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Distinct().Take(8).ToArray();
        if (words.Length < 2 || Searcher.PatternOf(query) is not null)
        {
            var places = Places(text, query);
            hasAll = places.Count > 0;
            return hasAll ? places[0].Start : null;
        }

        int together = System.Globalization.CultureInfo.InvariantCulture.CompareInfo.IndexOf(text, string.Join(' ', words), System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace);
        if (together >= 0)
            return together;
        (int Count, int Start)? rarest = null;
        foreach (var word in words)
            if (Places(text, word) is not [var first, ..] places)
                hasAll = false;
            else if (rarest is null || places.Count < rarest.Value.Count)
                rarest = (places.Count, first.Start);
        return rarest?.Start;
    }

    /// <summary>The line around the first word of a search, for a long text that starts with something else. Null when it is not in it.</summary>
    public static string? Around(string text, string query, int limit)
    {
        if (PlaceOf(text, query, out _) is not { } place)
            return null;
        // Enough to fill the line, when there is not much after it.
        const int fits = 48;
        int start = Math.Max(0, Math.Min(place - 24, text.Length - fits));
        // From the start of a word, if there is one near.
        while (start > 0 && start < place && !char.IsWhiteSpace(text[start - 1]))
            start++;
        return (start > 0 ? "…" : "") + OneLineOf(text[start..Math.Min(text.Length, start + limit * 2)], limit);
    }

    /// <summary>Whether it is better read in letters of the same width: a program, a command, or something like JSON.</summary>
    public static bool LooksLikeCode(string text)
    {
        var part = text.Length > 4000 ? text[..4000] : text;
        if (Command().IsMatch(part) || part.Trim() is ['{', .., '}'] or ['[', .., ']'] && part.Contains("\":", StringComparison.Ordinal))
            return true;
        var lines = part.Split('\n').Where(line => line.Trim().Length > 0).ToArray();
        if (lines.Length == 0)
            return false;
        int signs = part.Count(letter => letter is '{' or '}' or ';' or '=' or '<' or '>' or '(' or ')' or '[' or ']' or '|' or '$' or '_' or '\\');
        int ends = lines.Count(line => line.TrimEnd()[^1] is ';' or '{' or '}' or ')' or ']' or '>' or ':' or ',');
        int indented = lines.Count(line => line[0] is ' ' or '\t');
        double share = (double)signs / part.Length;
        return lines.Length == 1 ? share > 0.09 && part.Length > 12 : share > 0.03 && (ends * 2 >= lines.Length || indented * 3 >= lines.Length) || share > 0.08;
    }

    /// <summary>A line for a terminal or a database, by how it starts.</summary>
    [GeneratedRegex(@"\A\s*(?:(?:\$ )?(?:git|npm|npx|pnpm|docker|kubectl|ssh|scp|curl|sudo|winget|cargo|dotnet) [^\s.,]\S*[^\n]*(?<![.?!])\s*\z|SELECT\s.+\sFROM\s|INSERT INTO\s|UPDATE\s.+\sSET\s|DELETE FROM\s|CREATE TABLE\s)", RegexOptions.Singleline)]
    private static partial Regex Command();

    private static string OneLineOf(string text, int limit)
    {
        var line = new StringBuilder(Math.Min(text.Length, limit));
        bool space = false;
        foreach (char letter in text)
        {
            if (char.IsWhiteSpace(letter) || char.IsControl(letter))
            {
                space = line.Length > 0;
                continue;
            }

            if (space)
                line.Append(' ');
            space = false;
            line.Append(letter);
            if (line.Length >= limit)
            {
                // Not in the middle of an emoji or another letter of two parts.
                if (char.IsHighSurrogate(letter))
                    line.Length--;
                line.Append('…');
                break;
            }
        }

        return line.ToString();
    }

    /// <summary>Lowercase and without accents, so that "resume" finds "Résumé".</summary>
    public static string Fold(string text)
    {
        bool plain = true;
        foreach (char letter in text)
            if (letter > 127 || letter is >= 'A' and <= 'Z')
            {
                plain = false;
                break;
            }

        if (plain)
            return text;
        var folded = new StringBuilder(text.Length);
        foreach (char letter in Decompose(text))
            if (CharUnicodeInfo.GetUnicodeCategory(letter) != UnicodeCategory.NonSpacingMark)
                folded.Append(char.ToLowerInvariant(letter));
        return folded.ToString();
    }

    /// <summary>Anything can be on a clipboard, also halves of letters and numbers that are none. .NET refuses to take those apart.</summary>
    private static string Decompose(string text)
    {
        try
        {
            return text.Normalize(NormalizationForm.FormD);
        }
        catch (ArgumentException)
        {
            var clean = new StringBuilder(text.Length);
            foreach (var letter in text.EnumerateRunes()) // halves become U+FFFD
                clean.Append((letter.Value & 0xFFFE) == 0xFFFE || letter.Value is >= 0xFDD0 and <= 0xFDEF ? "\uFFFD" : letter.ToString());
            return clean.ToString().Normalize(NormalizationForm.FormD);
        }
    }

    /// <summary>The words of HTML, for copies that came without plain text.</summary>
    public static string TextOfHtml(string html)
    {
        var text = Regex.Replace(html, @"<(script|style)\b[^>]*>.*?</\1>", "", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"<(br|/p|/div|/tr|/h[1-6]|/li)\b[^>]*>", "\n", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, "<[^>]+>", "");
        return System.Net.WebUtility.HtmlDecode(text).Trim();
    }
}
