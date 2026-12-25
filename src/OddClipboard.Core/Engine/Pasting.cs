using OddClipboard.Platform;

namespace OddClipboard;

/// <summary>Puts copies on the clipboard as they should be pasted, and has them pasted. Used on a background thread.</summary>
public sealed class Pasting(IClipboard clipboard, IPaster paster, History history, SettingsFile settings)
{
    /// <summary>Programs read the clipboard only some time after they were told to paste. The next copy has to wait for that.</summary>
    internal TimeSpan BetweenPastes { get; set; } = TimeSpan.FromMilliseconds(250);

    /// <summary>Off for a history that was only opened to look into it.</summary>
    internal bool MarksPasted { get; init; } = true;

    /// <summary>
    /// Pastes these copies in this order. Several texts are put together, one per line, and pasted at once. Anything else
    /// goes one after the other.
    /// </summary>
    public PasteResult Paste(IReadOnlyList<long> ids, EnterDoes how, PasteTarget target, DateTime? now = null, bool plain = false)
    {
        var parts = new List<(ClipEntry Entry, ClipContent Content, bool IsSecret)>();
        foreach (long id in ids)
            if (history.Find(id) is { } entry && history.Load(id) is { } content)
                parts.Add((entry, Prepare(entry, content, plain || how == EnterDoes.PastePlain, now ?? DateTime.Now, out bool fromSecret), entry.IsSensitive || fromSecret));
        if (parts.Count == 0)
            return PasteResult.Failed;

        bool secret = parts.Exists(part => part.IsSecret);
        var result = PasteResult.OnlyCopied;
        if (parts.Count == 1 || parts.TrueForAll(part => part.Entry.Kind is ClipKind.Text or ClipKind.Link or ClipKind.Color && part.Content.Text is not null) || how == EnterDoes.Copy)
        {
            var content = parts.Count == 1 ? parts[0].Content : Join([.. parts.Select(part => part.Content)]);
            if (!clipboard.Write(content, secret))
                return PasteResult.Failed;
            if (how != EnterDoes.Copy)
                result = paster.Paste(target);
        }
        else
        {
            for (int i = 0; i < parts.Count; i++)
            {
                if (i > 0)
                    Thread.Sleep(BetweenPastes);
                if (!clipboard.Write(parts[i].Content, parts[i].IsSecret))
                    return PasteResult.Failed;
                result = paster.Paste(target);
                if (result != PasteResult.Pasted)
                    break; // only one fits on the clipboard, so the user pastes the first one
            }
        }

        foreach (var (entry, _, _) in MarksPasted ? parts : [])
            history.MarkPasted(entry.Id, settings.Current.MovePastedUp && parts.Count == 1);
        return result;
    }

    /// <summary>Pastes a changed text. The copy it came from stays as it was.</summary>
    public PasteResult PasteText(string text, PasteTarget target, bool secret = false)
        => clipboard.Write(ClipContent.FromText(text), secret) ? paster.Paste(target) : PasteResult.Failed;

    /// <summary>Pastes the text of a snippet, with what it stands for filled in.</summary>
    public PasteResult PasteSnippet(string text, PasteTarget target) => PasteText(FillIn(text, DateTime.Now, out bool secret), target, secret);

    /// <summary>
    /// What is on the clipboard now, without its looks. For the shortcut that pastes plain text without a window. A password
    /// stays marked as one, so that other programs still do not keep it.
    /// </summary>
    public PasteResult PastePlainNow(PasteTarget target)
        => clipboard.ReadText() is { Text.Length: > 0 } now ? PasteText(now.Text, target, now.IsSecret) : PasteResult.Failed;

    private ClipContent Prepare(ClipEntry entry, ClipContent content, bool plain, DateTime now, out bool secret)
    {
        secret = false;
        if (entry.IsSnippet && content.Text is { } snippet)
            return ClipContent.FromText(FillIn(snippet, now, out secret));
        return plain ? content.AsPlainText() : content;
    }

    private string FillIn(string snippet, DateTime now, out bool secret)
    {
        var there = snippet.Contains("{clipboard}", StringComparison.OrdinalIgnoreCase) ? clipboard.ReadText() : default;
        secret = there.IsSecret;
        return Transforms.FillIn(snippet, now, there.Text);
    }

    private static ClipContent Join(IReadOnlyList<ClipContent> parts)
    {
        // Files stay files when all of them are.
        if (parts.All(part => part.Files.Count > 0))
            return ClipContent.FromFiles(parts.SelectMany(part => part.Files).Distinct());
        return ClipContent.FromText(string.Join(Environment.NewLine, parts.Select(part => part.AsPlainText().Text).OfType<string>()));
    }
}
