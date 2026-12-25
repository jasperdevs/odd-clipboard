using System.Text.RegularExpressions;

namespace OddClipboard;

public enum RuleDoes { Skip, Replace, Change, Group }

/// <summary>What the user wants to happen with some copies, before they are kept. All that is set has to fit.</summary>
public sealed class CopyRule
{
    /// <summary>What has to be in the text. Empty is any text.</summary>
    public string Find { get; set; } = "";

    /// <summary><see cref="Find"/> is a regular expression.</summary>
    public bool IsPattern { get; set; }

    /// <summary>The program it has to come from, or a part of its name. Empty is any.</summary>
    public string App { get; set; } = "";
    public RuleDoes Does { get; set; }

    /// <summary>What it is replaced with, the id of a <see cref="Transform"/>, or the name of a group.</summary>
    public string With { get; set; } = "";
    public bool IsOff { get; set; }
}

/// <summary>Tries the rules of the user on a text.</summary>
public static class Rules
{
    /// <summary>Takes away fonts and colors. It is a change like those of <see cref="Transforms"/>, but not one of the text.</summary>
    public const string Plain = "plain";

    /// <summary>A pattern can be written so that it takes forever. Then the rule does not fit.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromMilliseconds(200);

    /// <summary>Longer texts are not searched to their end.</summary>
    private const int Longest = 1_000_000;

    /// <summary>Why it can't work, for the user, or null.</summary>
    public static string? ProblemOf(CopyRule rule)
    {
        if (rule.Find.Length == 0 && string.IsNullOrWhiteSpace(rule.App))
            return "Say what the copy has in it, or which app it comes from.";
        if (rule.Does == RuleDoes.Replace && rule.Find.Length == 0)
            return "Say what is replaced.";
        if (rule.Does == RuleDoes.Change && rule.With != Plain && Transforms.Find(rule.With) is null)
            return "Choose a change.";
        if (rule.Does == RuleDoes.Group && string.IsNullOrWhiteSpace(rule.With))
            return "Say which group.";
        if (rule is { IsPattern: true, Find.Length: > 0 })
        {
            try
            {
                Regex.Match("", rule.Find, RegexOptions.IgnoreCase, Patience);
            }
            catch (ArgumentException)
            {
                return "This is no regular expression.";
            }
        }

        return null;
    }

    public static bool Fits(CopyRule rule, string? text, string? app)
    {
        if (rule.IsOff || ProblemOf(rule) is not null)
            return false;
        if (rule.App.Trim() is { Length: > 0 } wanted && app?.Contains(wanted, StringComparison.OrdinalIgnoreCase) != true)
            return false;
        if (rule.Find.Length == 0)
            return true;
        if (string.IsNullOrEmpty(text))
            return false;
        if (!rule.IsPattern)
            return text.Contains(rule.Find, StringComparison.CurrentCultureIgnoreCase);
        try
        {
            return Regex.IsMatch(text.Length > Longest ? text[..Longest] : text, rule.Find, RegexOptions.IgnoreCase | RegexOptions.Multiline, Patience);
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }

    private static string Replace(CopyRule rule, string text)
    {
        if (!rule.IsPattern)
            return rule.With.Length > 0 || rule.Find.Length == 0 ? text.Replace(rule.Find, rule.With, StringComparison.CurrentCultureIgnoreCase)
                // Without a word there is one space between the others, and not two.
                : Regex.Replace(text, Regex.Escape(rule.Find) + "( ?)", found => found.Index == 0 || char.IsWhiteSpace(text[found.Index - 1]) ? "" : found.Groups[1].Value, RegexOptions.IgnoreCase);
        try
        {
            return Regex.Replace(text, rule.Find, rule.With, RegexOptions.IgnoreCase | RegexOptions.Multiline, Patience);
        }
        catch (RegexMatchTimeoutException)
        {
            return text;
        }
    }

    /// <summary>What becomes of a copy: null when it should not be kept, or what is kept, and in which group.</summary>
    public static (ClipContent? Content, string? Group) Apply(IReadOnlyList<CopyRule> rules, ClipContent content, string? words, string? app)
    {
        string? group = null;
        foreach (var rule in rules)
        {
            if (!Fits(rule, words, app))
                continue;
            switch (rule.Does)
            {
                case RuleDoes.Skip:
                    return (null, null);
                case RuleDoes.Group:
                    group = rule.With.Trim();
                    break;
                // Only texts can be changed. The names of files are text too, but changing them would point somewhere else.
                case RuleDoes.Replace or RuleDoes.Change when content.Files.Count == 0 && words is not null:
                    if (rule is { Does: RuleDoes.Change, With: Plain })
                    {
                        if (content.Has(ClipFormats.Html) || content.Has(ClipFormats.Rtf))
                            content = ClipContent.FromText(words);
                        break;
                    }

                    string changed = rule.Does == RuleDoes.Replace ? Replace(rule, words) : Transforms.Find(rule.With)?.Apply(words) ?? words;
                    if (changed == words)
                        break;
                    if (string.IsNullOrWhiteSpace(changed))
                        return (null, null); // nothing is left of it
                    (content, words) = (ClipContent.FromText(changed), changed);
                    break;
            }
        }

        return (content, group);
    }
}
