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
    /// Pastes these copies in this order. Several texts are put together as the settings say, and pasted at once. Anything else
    /// goes one after the other.
    /// </summary>
    public PasteResult Paste(IReadOnlyList<long> ids, EnterDoes how, PasteTarget target, DateTime? now = null, bool plain = false, IReadOnlyDictionary<string, string>? answers = null, JoinWith? join = null)
    {
        var parts = new List<(ClipEntry Entry, ClipContent Content, bool IsSecret)>();
        foreach (long id in ids)
            if (history.Find(id) is { } entry && history.Load(id) is { } content)
                parts.Add((entry, Prepare(entry, content, plain || how == EnterDoes.PastePlain, now ?? DateTime.Now, answers, out bool fromSecret), entry.IsSensitive || fromSecret));
        if (parts.Count == 0)
            return PasteResult.Failed;

        bool secret = parts.Exists(part => part.IsSecret);
        var result = PasteResult.OnlyCopied;
        if (parts.Count == 1 || parts.TrueForAll(part => part.Entry.Kind is ClipKind.Text or ClipKind.Link or ClipKind.Color && part.Content.Text is not null) || how == EnterDoes.Copy)
        {
            var content = parts.Count == 1 ? parts[0].Content : Join([.. parts.Select(part => part.Content)], join ?? settings.Current.JoinWith);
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
    public PasteResult PasteSnippet(string text, PasteTarget target, IReadOnlyDictionary<string, string>? answers = null) => PasteText(FillIn(text, DateTime.Now, answers, out bool secret), target, secret);

    /// <summary>What the snippets among these ask for before they can be pasted.</summary>
    public IReadOnlyList<Blank> Blanks(IReadOnlyList<long> ids) =>
        [.. ids.Where(id => history.Find(id)?.IsSnippet == true).SelectMany(id => SnippetText.Blanks(history.Load(id)?.Text ?? "")).DistinctBy(blank => blank.Name, StringComparer.CurrentCultureIgnoreCase)];

    /// <summary>
    /// What is on the clipboard now, without its looks. For the shortcut that pastes plain text without a window. A password
    /// stays marked as one, so that other programs still do not keep it.
    /// </summary>
    public PasteResult PastePlainNow(PasteTarget target)
        => clipboard.ReadText() is { Text.Length: > 0 } now ? PasteText(now.Text, target, now.IsSecret) : PasteResult.Failed;

    /// <summary>Types the words of a copy instead of pasting them, for places that don't let anyone paste.</summary>
    public PasteResult TypeOut(long id, PasteTarget target, IReadOnlyDictionary<string, string>? answers = null)
    {
        if (history.Find(id) is not { } entry || history.Load(id) is not { } content || Prepare(entry, content, true, DateTime.Now, answers, out _).AsPlainText().Text is not { Length: > 0 } text)
            return PasteResult.Failed;
        return paster.Type(text, target);
    }

    private IReadOnlyList<long> _older = [];
    private int _at;
    private long _pressed;

    /// <summary>
    /// The copy before the last one, and with each more press within a minute one that is older still. The order is that of the
    /// first press, because what is pasted would move up otherwise.
    /// </summary>
    public PasteResult PastePrevious(PasteTarget target, long? now = null)
    {
        long time = now ?? Environment.TickCount64;
        if (_older.Count == 0 || time - _pressed > 60_000)
            (_older, _at) = ([.. history.Copies.Skip(1).Take(200).Select(entry => entry.Id)], 0);
        _pressed = time;
        while (_at < _older.Count && history.Find(_older[_at]) is null)
            _at++;
        if (_at >= _older.Count)
            return PasteResult.Failed;
        long id = _older[_at++];
        if (history.Find(id) is not { } entry || history.Load(id) is not { } content)
            return PasteResult.Failed;
        if (!clipboard.Write(settings.Current.Enter == EnterDoes.PastePlain ? content.AsPlainText() : content, entry.IsSensitive))
            return PasteResult.Failed;
        history.MarkPasted(id, moveUp: false);
        return paster.Paste(target);
    }

    /// <summary>What another program gets when these are dragged into it. Null when they can't go together.</summary>
    public ClipContent? ForDragging(IReadOnlyList<long> ids)
    {
        var parts = new List<ClipContent>();
        foreach (long id in ids)
            if (history.Find(id) is { } entry && history.Load(id) is { } content)
                parts.Add(Prepare(entry, content, settings.Current.Enter == EnterDoes.PastePlain && content.Files.Count == 0, DateTime.Now, null, out _));
        return parts.Count switch
        {
            0 => null,
            1 => parts[0],
            _ when parts.TrueForAll(part => part.Files.Count > 0 || part.Text is not null) => Join(parts, settings.Current.JoinWith),
            _ => null
        };
    }

    private ClipContent Prepare(ClipEntry entry, ClipContent content, bool plain, DateTime now, IReadOnlyDictionary<string, string>? answers, out bool secret)
    {
        secret = false;
        if (entry.IsSnippet && content.Text is { } snippet)
            return ClipContent.FromText(FillIn(snippet, now, answers, out secret));
        return plain ? content.AsPlainText() : content;
    }

    private string FillIn(string snippet, DateTime now, IReadOnlyDictionary<string, string>? answers, out bool secret)
    {
        var there = SnippetText.NeedsClipboard(snippet) ? clipboard.ReadText() : default;
        secret = there.IsSecret;
        return SnippetText.FillIn(snippet, now, there.Text, answers);
    }

    private static ClipContent Join(IReadOnlyList<ClipContent> parts, JoinWith join)
    {
        // Files stay files when all of them are.
        if (parts.All(part => part.Files.Count > 0))
            return ClipContent.FromFiles(parts.SelectMany(part => part.Files).Distinct());
        return ClipContent.FromText(string.Join(Between(join), parts.Select(part => part.AsPlainText().Text).OfType<string>()));
    }

    public static string Between(JoinWith how) => how switch
    {
        JoinWith.EmptyLine => Environment.NewLine + Environment.NewLine,
        JoinWith.Space => " ",
        JoinWith.Comma => ", ",
        JoinWith.Tab => "\t",
        JoinWith.Nothing => "",
        _ => Environment.NewLine
    };
}
