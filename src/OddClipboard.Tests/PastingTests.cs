using OddClipboard.Platform;

namespace OddClipboard.Tests;

public class PastingTests : InFolder
{
    private sealed class Noting : IPaster
    {
        public StandInClipboard Clipboard { get; } = new();
        public List<string> Pasted { get; } = [];
        public PasteResult Result { get; set; } = PasteResult.Pasted;
        public bool CanPaste => Result == PasteResult.Pasted;
        public PasteTarget FindTarget() => new(1, "editor", null);
        public void AskForPermission() { }

        public PasteResult Paste(PasteTarget target)
        {
            Pasted.Add(Clipboard.Content!.Text ?? string.Join("|", Clipboard.Content.Formats.Select(format => format.Name)));
            return Result;
        }
    }

    private static readonly byte[] Pixel = Png.Write(new Picture(1, 1, [1, 2, 3, 255]));

    private (Pasting, History, Noting) Set(Action<Settings>? change = null)
    {
        var settings = new SettingsFile(Path.Combine(Folder, "settings.json"));
        if (change is not null)
            settings.Change(change);
        var history = History.InMemory();
        var paster = new Noting();
        return (new Pasting(paster.Clipboard, paster, history, settings) { BetweenPastes = TimeSpan.Zero }, history, paster);
    }

    [Fact]
    public void Pastes_with_every_form_or_only_the_words()
    {
        var (pasting, history, paster) = Set();
        var bold = new ClipContent([new(ClipFormats.Text, "bold"u8.ToArray()), new(ClipFormats.Html, "<b>bold</b>"u8.ToArray())]);
        long id = history.Add(bold)!.Id;
        Assert.Equal(PasteResult.Pasted, pasting.Paste([id], EnterDoes.Paste, new(1, null, null)));
        Assert.Equal("<b>bold</b>", paster.Clipboard.Content!.Html);
        pasting.Paste([id], EnterDoes.PastePlain, new(1, null, null));
        Assert.Null(paster.Clipboard.Content!.Html);
        Assert.Equal("bold", paster.Clipboard.Content.Text);
        Assert.Equal(2, history.Find(id)!.TimesPasted);
    }

    [Fact]
    public void Only_copies_when_asked_to()
    {
        var (pasting, history, paster) = Set();
        Assert.Equal(PasteResult.OnlyCopied, pasting.Paste([history.Add(ClipContent.FromText("a"))!.Id], EnterDoes.Copy, new(1, null, null)));
        Assert.Equal("a", paster.Clipboard.Content!.Text);
        Assert.Empty(paster.Pasted);
    }

    [Fact]
    public void Pastes_several_texts_at_once_and_pictures_one_by_one()
    {
        var (pasting, history, paster) = Set();
        long a = history.Add(ClipContent.FromText("a"))!.Id, b = history.Add(ClipContent.FromText("https://b.example"))!.Id;
        long picture = history.Add(new ClipContent([new(ClipFormats.Png, Pixel)]))!.Id;
        pasting.Paste([a, b], EnterDoes.Paste, new(1, null, null));
        Assert.Equal(["a" + Environment.NewLine + "https://b.example"], paster.Pasted);
        paster.Pasted.Clear();
        pasting.Paste([a, picture, b], EnterDoes.Paste, new(1, null, null));
        Assert.Equal(["a", "image/png", "https://b.example"], paster.Pasted);
        // In a row, they do not change places.
        Assert.Equal([picture, b, a], history.Entries.Select(entry => entry.Id));
    }

    [Fact]
    public void Stops_after_the_first_when_the_user_has_to_paste()
    {
        var (pasting, history, paster) = Set();
        paster.Result = PasteResult.OnlyCopied;
        long a = history.Add(ClipContent.FromText("a"))!.Id, picture = history.Add(new ClipContent([new(ClipFormats.Png, Pixel)]))!.Id;
        Assert.Equal(PasteResult.OnlyCopied, pasting.Paste([picture, a], EnterDoes.Paste, new(1, null, null)));
        Assert.Single(paster.Pasted);
        Assert.True(paster.Clipboard.Content!.Has(ClipFormats.Png));
    }

    [Fact]
    public void Moves_up_what_was_pasted_unless_it_should_not()
    {
        foreach (bool moves in (bool[])[true, false])
        {
            var (pasting, history, _) = Set(all => all.MovePastedUp = moves);
            long old = history.Add(ClipContent.FromText("old"))!.Id;
            history.Add(ClipContent.FromText("new"));
            pasting.Paste([old], EnterDoes.Paste, new(1, null, null));
            Assert.Equal(moves ? "old" : "new", history.Entries[0].Text);
        }
    }

    [Fact]
    public void Asks_others_not_to_keep_a_secret()
    {
        var (pasting, history, paster) = Set();
        long id = history.Add(ClipContent.FromText("4111 1111 1111 1111"), onlyInMemory: true)!.Id;
        pasting.Paste([id], EnterDoes.Paste, new(1, null, null));
        Assert.True(paster.Clipboard.WasSecret);
    }

    [Fact]
    public void A_password_stays_one_when_it_is_pasted_as_plain_text_or_in_a_snippet()
    {
        var (pasting, history, paster) = Set();
        paster.Clipboard.Copy(new ClipSnapshot(ClipContent.FromText("hunter2")) { IsSecret = true });
        Assert.Equal(PasteResult.Pasted, pasting.PastePlainNow(new(1, null, null)));
        Assert.True(paster.Clipboard.WasSecret);
        long id = history.AddSnippet("", "password: {clipboard}").Id;
        pasting.Paste([id], EnterDoes.Paste, new(1, null, null));
        Assert.True(paster.Clipboard.WasSecret);
        paster.Clipboard.Copy(new ClipSnapshot(ClipContent.FromText("no secret")));
        pasting.PastePlainNow(new(1, null, null));
        Assert.False(paster.Clipboard.WasSecret);
    }

    [Fact]
    public void Files_as_plain_text_are_their_paths()
    {
        var content = new ClipContent([.. ClipContent.FromFiles(["/a/b.txt"]).Formats.Where(format => format.Name == ClipFormats.Files), new(ClipFormats.Text, "b.txt"u8.ToArray())]);
        Assert.Equal("/a/b.txt", content.AsPlainText().Text);
    }

    [Fact]
    public void Fills_in_snippets()
    {
        var (pasting, history, paster) = Set();
        paster.Clipboard.Write(ClipContent.FromText("Ada"));
        long id = history.AddSnippet("Hello", "Hi {clipboard}, 100% {unknown}").Id;
        pasting.Paste([id], EnterDoes.Paste, new(1, null, null));
        Assert.Equal(["Hi Ada, 100% {unknown}"], paster.Pasted);
    }

    [Fact]
    public void Says_so_when_a_copy_is_gone()
    {
        var (pasting, history, paster) = Set();
        long id = history.Add(ClipContent.FromText("a"))!.Id;
        history.Delete([id]);
        Assert.Equal(PasteResult.Failed, pasting.Paste([id], EnterDoes.Paste, new(1, null, null)));
        Assert.Empty(paster.Pasted);
        Assert.Equal(PasteResult.Failed, pasting.PastePlainNow(new(1, null, null)));
    }
}
