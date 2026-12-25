namespace OddClipboard.Tests;

public class TextTests
{
    [Theory]
    [InlineData("https://example.com/a?b=c", ClipKind.Link)]
    [InlineData("  www.example.com \n", ClipKind.Link)]
    [InlineData("see https://example.com", ClipKind.Text)]
    [InlineData("#0B7A4B", ClipKind.Color)]
    [InlineData("#fff", ClipKind.Color)]
    [InlineData("#12345", ClipKind.Text)]
    [InlineData("rgb(11, 122, 75)", ClipKind.Color)]
    [InlineData("rgb(300, 1, 1)", ClipKind.Text)]
    [InlineData("hsl(155 83% 26% / 50%)", ClipKind.Color)]
    [InlineData("مرحبا بالعالم", ClipKind.Text)]
    public void Tells_what_a_text_is(string text, ClipKind kind) => Assert.Equal(kind, TextRules.KindOf(ClipContent.FromText(text)));

    [Theory]
    [InlineData("Total: € 1.249,00", "1249")]
    [InlineData("Call +49 170 5551234 after six", "1705551234")]
    [InlineData("4 020-1234", "0201234")]
    [InlineData("12.50 and 13.75", "1375")]
    public void Numbers_are_found_without_what_is_between_their_digits(string text, string typed)
    {
        using var history = History.InMemory();
        history.Add(ClipContent.FromText(text));
        history.Add(ClipContent.FromText("Nothing with 77 in it"));
        Assert.Equal(text, Assert.Single(Searcher.Find(history.Entries, typed, history)).Entry.Text);
    }

    [Theory]
    [InlineData("git push origin main", true)]
    [InlineData("SELECT name FROM people WHERE age > 30", true)]
    [InlineData("{\"name\": \"Ada\", \"age\": 36}", true)]
    [InlineData("npm install --save-dev vite", true)]
    [InlineData("Select a chair from the list and update it", false)]
    [InlineData("[1] See the first note.", false)]
    [InlineData("Git is what we use. It works well.", false)]
    [InlineData("Best regards, Ada", false)]
    public void Code_is_known_by_how_it_starts(string text, bool isCode) => Assert.Equal(isCode, TextRules.LooksLikeCode(text));

    [Fact]
    public void Reads_colors()
    {
        Assert.True(TextRules.TryReadColor("#0B7A4B80", out var hex));
        Assert.Equal((0x0B, 0x7A, 0x4B, 0x80), (hex.R, hex.G, hex.B, hex.A));
        Assert.True(TextRules.TryReadColor("hsl(120, 100%, 50%)", out var green));
        Assert.Equal((0, 255, 0, 255), (green.R, green.G, green.B, green.A));
    }

    [Fact]
    public void One_line_never_cuts_an_emoji()
    {
        Assert.Equal("a b c", TextRules.OneLine("  a\r\n\tb   c ", 100));
        string line = TextRules.OneLine(new string('x', 9) + "😀 more", 10);
        Assert.Equal(new string('x', 9) + "…", line);
    }

    [Fact]
    public void Text_of_html_has_no_scripts() => Assert.Equal("Hi & you\nthere", TextRules.TextOfHtml("<style>p{}</style><p>Hi &amp; you</p><script>evil()</script><b>there</b>"));

    [Theory]
    [InlineData("upper", "straße", "STRASSE|STRAßE")]
    [InlineData("title", "don't STOP the 3rd time", "Don't Stop The 3rd Time")]
    [InlineData("trim", "  a  \r\n b \r\n\r\n", "a\r\n b")]
    [InlineData("oneline", "a\n b\n", "a b")]
    [InlineData("cleanlinks", "https://example.com/?utm_source=x&id=7&fbclid=1#top", "https://example.com/?id=7#top")]
    [InlineData("cleanlinks", "Look: https://example.com/a?utm_medium=mail.", "Look: https://example.com/a.")]
    [InlineData("cleanlinks", "https://youtu.be/abc?si=123&t=5", "https://youtu.be/abc?t=5")]
    [InlineData("cleanlinks", "https://example.com/?si=km", "https://example.com/?si=km")]
    public void Changes_text(string id, string from, string to) => Assert.Contains(Transforms.Find(id)!.Apply(from), to.Split('|'));

    [Fact]
    public void Tidies_json_and_leaves_the_rest_alone()
    {
        var tidy = Transforms.Find("json")!;
        Assert.Equal("{\n  \"a\": [\n    1,\n    \"é\"\n  ]\n}", tidy.Apply("{\"a\":[1,\"é\"],}")!.ReplaceLineEndings("\n"));
        Assert.Null(tidy.Apply("not json"));
        Assert.Null(tidy.Apply("{broken"));
        Assert.Null(tidy.Apply(""));
    }

    [Fact]
    public void Numbers_in_json_stay_as_they_were_written() => Assert.Contains("1.10", Transforms.Find("json")!.Apply("[1.10, 12345678901234567890123]"));

    [Fact]
    public void Every_change_takes_empty_and_odd_text()
    {
        foreach (var transform in Transforms.All)
            foreach (var text in (string[])["", " ", "\0", "\ud800", "👩‍👩‍👧", "https://?", new string('[', 5000)])
                transform.Apply(text);
    }

    [Theory]
    [InlineData("4111 1111 1111 1111", SecretKind.CardNumber)]
    [InlineData("378282246310005", SecretKind.CardNumber)]
    [InlineData("3782 822463 10005", SecretKind.CardNumber)]
    [InlineData("4111 1111 1111 1112", SecretKind.None)]
    [InlineData("my card is 4111 1111 1111 1111 ok?", SecretKind.None)]
    [InlineData("+49 151 23456789", SecretKind.None)]
    [InlineData("AKIAIOSFODNN7EXAMPLE", SecretKind.AccessKey)]
    [InlineData("just a normal sentence", SecretKind.None)]
    [InlineData("sk-is-a-normal-start", SecretKind.None)]
    public void Finds_secrets(string text, SecretKind kind) => Assert.Equal(kind, SecretFinder.Find(text));

    [Fact]
    public void Finds_keys_of_services_and_private_keys()
    {
        // Put together here, so that nobody's scanner takes this file for a leak.
        Assert.Equal(SecretKind.AccessKey, SecretFinder.Find("ghp" + "_" + new string('a', 36)));
        Assert.Equal(SecretKind.PrivateKey, SecretFinder.Find("-----BEGIN " + "OPENSSH PRIVATE KEY-----\nabc\n-----END"));
        Assert.Equal(SecretKind.None, SecretFinder.Find("-----BEGIN PUBLIC KEY-----\nabc"));
    }

    [Theory]
    [InlineData("Password: Tr0ub4dor&3", SecretKind.Password)]
    [InlineData("Sommer!2026xT9", SecretKind.Password)]
    [InlineData("Tr0ub4dor&3", SecretKind.Password)]
    [InlineData("Passw0rd@Home", SecretKind.Password)]
    [InlineData("Ada.Lovelace1@Example.com", SecretKind.None)]
    [InlineData("Report2026!final.pdf", SecretKind.None)]
    [InlineData("https://Example.com/A1?b=2", SecretKind.None)]
    [InlineData("Invoice-2026_A17", SecretKind.None)]
    [InlineData("C#2026Course", SecretKind.None)]
    [InlineData("Hello World 2026!", SecretKind.None)]
    [InlineData("margin:0!Important1", SecretKind.None)]
    [InlineData("Really2026", SecretKind.None)]
    [InlineData("pwd=hunter2x", SecretKind.Password)]
    [InlineData("Password: required", SecretKind.None)]
    [InlineData("Password: ask Anna for it", SecretKind.None)]
    [InlineData("password = readLine1();", SecretKind.None)]
    public void Finds_a_password_with_its_name(string text, SecretKind kind) => Assert.Equal(kind, SecretFinder.Find(text));

    [Fact]
    public void Searches_all_of_a_long_text()
    {
        using var history = History.InMemory();
        var lines = string.Join('\n', Enumerable.Range(1, 9000).Select(i => $"Line {i}: a cup of coffee"));
        var entry = history.Add(ClipContent.FromText(lines))!;
        Assert.True(entry.IsCut);
        Assert.Equal(lines, history.WholeText(entry));
        foreach (var query in (string[])["Line 155:", "8999", "/Line 8.99: /"])
        {
            Assert.Single(Searcher.Find(history.Entries, query, history));
            Assert.Single(Searcher.Find(history.Entries, query, history)); // from what it kept
        }

        Assert.Empty(Searcher.Find(history.Entries, "9001", history));
        Assert.Contains("Line 4155: a cup", TextRules.Around(lines, "line 4155:", 60));
        Assert.Contains("4155", TextRules.Around(lines, "4155 coffee", 60));
        // What fits is not cut off, only because the word is at the end.
        Assert.Contains("Delivery", TextRules.Around("Our office is closed. Delivery: Hauptstrasse 12, 10115 Berlin", "berlin", 120));
    }

    [Fact]
    public void Fills_in_snippets()
    {
        var now = new DateTime(2026, 3, 4, 15, 6, 0);
        Assert.Equal($"On {now:d} at {now:t}: hello", SnippetText.FillIn("On {date} at {TIME}: {clipboard}", now, "hello"));
        Assert.Equal("{other}", SnippetText.FillIn("{other}", now, null));
    }

    [Fact]
    public void Lists_of_files_survive_odd_names()
    {
        string folder = OperatingSystem.IsWindows() ? @"C:\Users\Zoë\" : "/home/zoë/";
        string[] names = [folder + "a b.txt", folder + "100% #1.txt", folder + "日本語.png", folder + "ü;,'&.txt"];
        Assert.Equal(names, ClipContent.FromFiles(names).Files);
        Assert.Empty(FileLists.Parse("# comment\r\nhttps://example.com\r\n\r\n"));
    }
}

public class SearchTests
{
    private static readonly History Some = Make();

    private static History Make()
    {
        var history = History.InMemory();
        foreach (var text in (string[])["the quarterly invoice for March", "Résumé of Anna", "git commit --amend", "order 48213", "conference in Reykjavík", "привет мир"])
            history.Add(ClipContent.FromText(text));
        history.AddSnippet("Address", "1 Main Street");
        return history;
    }

    private static string? Best(string query) => Searcher.Find(Some.Entries, query) is [var first, ..] ? first.Entry.Text : null;

    [Theory]
    [InlineData("invoice", "the quarterly invoice for March")]
    [InlineData("invioce", "the quarterly invoice for March")]
    [InlineData("invoi", "the quarterly invoice for March")]
    [InlineData("march quarterly", "the quarterly invoice for March")]
    [InlineData("resume", "Résumé of Anna")]
    [InlineData("reykjavik", "conference in Reykjavík")]
    [InlineData("confernce", "conference in Reykjavík")]
    [InlineData("48213", "order 48213")]
    [InlineData("ПРИВЕТ", "привет мир")]
    [InlineData("address", "1 Main Street")]
    public void Finds(string query, string text) => Assert.Equal(text, Best(query));

    [Theory]
    [InlineData("48214")]
    [InlineData("zebra")]
    [InlineData("invoice zebra")]
    [InlineData("")]
    [InlineData("   ")]
    public void Finds_nothing(string query) => Assert.Null(Best(query));

    [Fact]
    public void Finds_words_in_pictures()
    {
        using var history = History.InMemory();
        var entry = history.Add(new ClipContent([new ClipFormat(ClipFormats.Png, Png.Write(new Picture(2, 2, new byte[16])))]))!;
        Assert.Empty(Searcher.Find(history.Entries, "boarding"));
        history.SetPictureText(entry.Id, "Boarding pass");
        Assert.Single(Searcher.Find(history.Entries, "bording"));
    }

    [Fact]
    public void Searches_a_full_history_quickly()
    {
        using var history = History.InMemory();
        var random = new Random(1);
        string Word() => string.Concat(Enumerable.Range(0, random.Next(3, 10)).Select(_ => (char)('a' + random.Next(26))));
        for (int i = 0; i < 2000; i++)
            history.Add(ClipContent.FromText(string.Join(' ', Enumerable.Range(0, 60).Select(_ => Word()))));
        Searcher.Find(history.Entries, "warmup");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 5; i++)
            Searcher.Find(history.Entries, "clipbaord");
        // Far from the limit of what one notices, even on a slow machine.
        Assert.True(watch.ElapsedMilliseconds < 5 * 100, $"{watch.ElapsedMilliseconds / 5} ms");
    }

    [Theory]
    [InlineData("The kitchen invoice", "kichen", "kitchen")]
    [InlineData("The kitchen invoice", "invocie", "invoice")]
    [InlineData("Order 4711 and 4712", "4713", "")]
    [InlineData("Meeting in room 4", "meetnig", "Meeting")]
    [InlineData("a cat and a dog", "bat", "")]
    [InlineData("Order 4711, then INV-22", "/inv-\\d+/", "INV-22")]
    [InlineData("Café crème", "cafe", "Café")]
    public void The_words_that_were_found_are_marked_also_with_a_typo(string text, string query, string marked) =>
        Assert.Equal(marked, string.Join('|', TextRules.Places(text, query).Select(place => text.Substring(place.Start, place.Length))));
}
