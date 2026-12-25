using System.Text.RegularExpressions;

namespace OddClipboard;

/// <summary>What a copy looks like when it should not be kept.</summary>
public enum SecretKind { None, CardNumber, PrivateKey, AccessKey, Password }

/// <summary>
/// Recognizes card numbers and the keys of well-known services by their shape. It only looks at short copies that are
/// nothing else: a card number inside a long letter is not what this is for, and guessing there would lose people's text.
/// </summary>
public static partial class SecretFinder
{
    [GeneratedRegex(@"-----BEGIN (?:[A-Z0-9]+ )*PRIVATE KEY(?: BLOCK)?-----")]
    private static partial Regex PrivateKey();

    // Each has a fixed start that nothing else uses.
    [GeneratedRegex(@"^(?:" +
        @"(?:AKIA|ASIA)[0-9A-Z]{16}" +                                  // Amazon
        @"|gh[pousr]_[A-Za-z0-9]{36,255}|github_pat_[A-Za-z0-9_]{60,255}" + // GitHub
        @"|glpat-[A-Za-z0-9_\-]{20,}" +                                  // GitLab
        @"|xox[abposr]-[A-Za-z0-9\-]{10,}" +                             // Slack
        @"|(?:sk|rk|pk)_live_[A-Za-z0-9]{16,}" +                         // Stripe
        @"|sk-(?:ant-|proj-|or-)?[A-Za-z0-9_\-]{24,}" +                  // OpenAI, Anthropic, OpenRouter
        @"|AIza[0-9A-Za-z_\-]{35}" +                                     // Google
        @"|ya29\.[0-9A-Za-z_\-]{20,}" +
        @"|npm_[A-Za-z0-9]{36}" +
        @"|hf_[A-Za-z0-9]{30,}" +
        @"|SG\.[A-Za-z0-9_\-]{16,}\.[A-Za-z0-9_\-]{16,}" +               // SendGrid
        @"|dop_v1_[a-f0-9]{64}" +                                        // DigitalOcean
        @"|eyJ[A-Za-z0-9_\-]{8,}\.eyJ[A-Za-z0-9_\-]{8,}\.[A-Za-z0-9_\-]{8,}" + // a signed token
        @")$")]
    private static partial Regex AccessKey();

    /// <summary>With its name in front, as people send them to each other.</summary>
    [GeneratedRegex(@"^(?:password|passwort|kennwort|passcode|passphrase|pwd|mot de passe|contraseña|senha)\s*[:=]\s*(\S{6,64})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Password();

    private static bool IsPassword(string text) => Password().Match(text) is { Success: true } found && found.Groups[1].Value is var word
        && (word.Any(char.IsLetter) ? 1 : 0) + (word.Any(char.IsDigit) ? 1 : 0) + (word.Any(letter => !char.IsLetterOrDigit(letter)) ? 1 : 0) > 1 && word[^1] is not (';' or '{' or ')' or ',');

    /// <summary>
    /// One word as only a password is written: a capital letter, a small one, a number, and a sign that names, files,
    /// links, and code don't have in the middle of such a word.
    /// </summary>
    private static bool LooksLikePassword(ReadOnlySpan<char> word)
    {
        if (word.Length is < 8 or > 40)
            return false;
        bool upper = false, lower = false, digit = false, sign = false;
        foreach (char letter in word)
        {
            if (char.IsWhiteSpace(letter) || char.IsControl(letter) || letter > 0x24F || "/\\:()[]{}<>;,\"'`=|€£".Contains(letter))
                return false;
            upper |= char.IsUpper(letter);
            lower |= char.IsLower(letter);
            digit |= char.IsDigit(letter);
            sign |= "!?@$%^&*~+".Contains(letter);
        }

        // An address of a person, and one of a file or website with a sign in it.
        return upper && lower && digit && sign && !(word.LastIndexOf('.') is var dot && dot > 0 && (word.IndexOf('@') is >= 0 and var at && at < dot || word.Length - dot is >= 3 and <= 5 && !word[(dot + 1)..].ContainsAnyExcept("abcdefghijklmnopqrstuvwxyz")));
    }

    public static SecretKind Find(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return SecretKind.None;
        if (text.Length <= 16384 && PrivateKey().IsMatch(text))
            return SecretKind.PrivateKey;
        var trimmed = text.AsSpan().Trim();
        if (LooksLikePassword(trimmed))
            return SecretKind.Password;
        if (trimmed.Length is < 12 or > 4096)
            return SecretKind.None;
        if (trimmed.Length <= 23 && IsCardNumber(trimmed))
            return SecretKind.CardNumber;
        if (trimmed.IndexOfAny(' ', '\n', '\t') < 0 && AccessKey().IsMatch(trimmed))
            return SecretKind.AccessKey;
        return trimmed.Length <= 100 && IsPassword(trimmed.ToString()) ? SecretKind.Password : SecretKind.None;
    }

    /// <summary>13 to 19 digits, alone or in groups, that start like a card and pass the check every card number passes.</summary>
    internal static bool IsCardNumber(ReadOnlySpan<char> text)
    {
        Span<int> digits = stackalloc int[19];
        int count = 0;
        foreach (char letter in text)
        {
            if (letter is ' ' or '-')
                continue;
            if (letter is < '0' or > '9' || count == 19)
                return false;
            digits[count++] = letter - '0';
        }

        // Visa, Mastercard, American Express, Discover, JCB, UnionPay, Maestro.
        if (count < 13 || digits[0] is not (>= 2 and <= 6))
            return false;
        // Phone numbers and order numbers pass the check one time in ten, so groups have to look like a card's.
        if (text.IndexOfAny(' ', '-') >= 0 && !HasCardGroups(text))
            return false;
        int sum = 0;
        for (int i = 0; i < count; i++)
        {
            int digit = digits[count - 1 - i];
            if (i % 2 == 1)
            {
                digit *= 2;
                if (digit > 9)
                    digit -= 9;
            }

            sum += digit;
        }

        return sum % 10 == 0;
    }

    private static bool HasCardGroups(ReadOnlySpan<char> text)
    {
        Span<int> groups = stackalloc int[6];
        int count = 0, length = 0;
        foreach (char letter in text)
        {
            if (letter is ' ' or '-')
            {
                if (length == 0 || count == 5)
                    return false;
                groups[count++] = length;
                length = 0;
            }
            else
                length++;
        }

        groups[count++] = length;
        // 4-4-4-4 (and longer), or 4-6-5 as American Express prints it.
        if (count == 3)
            return groups[0] == 4 && groups[1] == 6 && groups[2] is 4 or 5;
        for (int i = 0; i < count - 1; i++)
            if (groups[i] != 4)
                return false;
        return count >= 4 && groups[count - 1] is >= 1 and <= 4;
    }
}
