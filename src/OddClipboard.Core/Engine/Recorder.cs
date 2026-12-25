namespace OddClipboard;

/// <summary>What became of a copy.</summary>
public enum Recorded { Kept, KeptAsSecret, Own, Paused, MarkedSecret, LeftOutApp, LooksSecret, TooLarge, Nothing, NotWanted, Rule }

/// <summary>Decides which copies are kept. It has all the rules about privacy, and nothing else in the app adds copies.</summary>
public sealed class Recorder(History history, Func<Settings> settings)
{
    /// <summary>Raised after each copy, with the entry it became, if any.</summary>
    public event Action<Recorded, ClipEntry?>? Done;

    public Recorded Add(ClipSnapshot snapshot)
    {
        var (result, entry) = Decide(snapshot);
        Done?.Invoke(result, entry);
        return result;
    }

    /// <summary>Whether it is worth reading what was copied at all. The clipboard asks this first, so a secret is not even read.</summary>
    public bool Wants(string? sourceApp) => !settings().IsPausedNow && !IsLeftOut(sourceApp);

    private bool IsLeftOut(string? app) => app is not null && settings().LeftOutApps.Any(name => string.Equals(name, app, StringComparison.OrdinalIgnoreCase));

    private (Recorded, ClipEntry?) Decide(ClipSnapshot snapshot)
    {
        var chosen = settings();
        if (snapshot.IsOwn)
            return (Recorded.Own, null);
        if (snapshot.IsSecret)
            return (Recorded.MarkedSecret, null);
        if (chosen.IsPausedNow)
            return (Recorded.Paused, null);
        if (IsLeftOut(snapshot.SourceApp))
            return (Recorded.LeftOutApp, null);
        if (snapshot.WasTooLarge && snapshot.Content.IsEmpty)
            return (Recorded.TooLarge, null);
        var content = snapshot.Content;
        bool hadPicture = content.Has(ClipFormats.Png);
        if (!chosen.KeepPictures && content.Has(ClipFormats.Png))
            content = new ClipContent(content.Formats.Where(format => format.Name != ClipFormats.Png));
        if (!chosen.KeepFiles && content.Has(ClipFormats.Files))
            return (Recorded.NotWanted, null);
        // A browser sends the picture and a piece of HTML that only points to it. Alone that would be an empty row.
        string? words = content.Text ?? (content.Html is { } html ? TextRules.TextOfHtml(html) : null);
        if (hadPicture && !content.Has(ClipFormats.Png) && string.IsNullOrWhiteSpace(words))
            return (Recorded.NotWanted, null);
        if (content.IsEmpty || (content.Formats.All(format => format.Name is ClipFormats.Text or ClipFormats.Html or ClipFormats.Rtf or ClipFormats.HtmlSource || format.Name.StartsWith(ClipFormats.NativePrefix, StringComparison.Ordinal)) && string.IsNullOrWhiteSpace(content.Text) && !content.Has(ClipFormats.Html)))
            return (Recorded.Nothing, null);
        if (content.Size > chosen.LargestMegabytes * 1024L * 1024)
            return (Recorded.TooLarge, null);

        if (chosen.CleanLinksAlways && content.Text is { } text && TextRules.IsLink(text.Trim()) && Transforms.CleanLinks(text) is var clean && clean != text)
            (content, words) = (ClipContent.FromText(clean), clean);
        var (kept, group) = Rules.Apply(chosen.Rules, content, words, snapshot.SourceApp);
        if (kept is null)
            return (Recorded.Rule, null);
        if (kept != content)
            (content, words) = (kept, kept.Text);
        bool secret = chosen.FindSecrets && SecretFinder.Find(words) != SecretKind.None;
        if (secret && chosen.SkipSecrets)
            return (Recorded.LooksSecret, null);
        var entry = history.Add(content, snapshot.SourceApp, onlyInMemory: secret);
        // What looks like a secret is not kept for good because of a rule. That takes someone who looked at it.
        if (entry is not null && group is not null && !secret)
            history.SetGroup(entry.Id, group);
        history.Trim(chosen.Limits, TimeSpan.FromMinutes(chosen.SecretMinutes));
        return entry is null ? (Recorded.Nothing, null) : (secret ? Recorded.KeptAsSecret : Recorded.Kept, entry);
    }
}
