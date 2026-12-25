using System.Globalization;
using OddClipboard.Platform;

namespace OddClipboard.Tests;

public class RuleTests
{
    private static (Recorded, ClipEntry?) Copy(string text, string app, params CopyRule[] rules)
    {
        ClipEntry? kept = null;
        var recorder = new Recorder(History.InMemory(), () => new Settings { Rules = [.. rules] });
        recorder.Done += (_, entry) => kept = entry;
        return (recorder.Add(new ClipSnapshot(ClipContent.FromText(text)) { SourceApp = app }), kept);
    }

    [Fact]
    public void Leaves_out_what_a_rule_says()
    {
        var rule = new CopyRule { Find = "confidential", App = "word" };
        Assert.Equal(Recorded.Rule, Copy("Strictly CONFIDENTIAL", "WINWORD.EXE", rule).Item1);
        Assert.Equal(Recorded.Kept, Copy("Strictly confidential", "notepad.exe", rule).Item1);
        Assert.Equal(Recorded.Kept, Copy("Hello", "WINWORD.EXE", rule).Item1);
        rule.IsOff = true;
        Assert.Equal(Recorded.Kept, Copy("Strictly confidential", "WINWORD.EXE", rule).Item1);
    }

    [Theory]
    [InlineData("a CONFIDENTIAL letter", "a letter")]
    [InlineData("Confidential letter", "letter")]
    [InlineData("nonconfidential letter", "non letter")]
    public void Taking_out_a_word_leaves_one_space(string text, string left) =>
        Assert.Equal(left, Copy(text, "mail", new CopyRule { Find = "confidential", Does = RuleDoes.Replace }).Item2!.Text);

    [Fact]
    public void Changes_and_groups_one_after_the_other()
    {
        var (_, entry) = Copy("  order 4711  ", "mail", new CopyRule { App = "mail", Does = RuleDoes.Change, With = "trim" }, new CopyRule { Find = @"order (\d+)", IsPattern = true, Does = RuleDoes.Replace, With = "https://shop.example/$1" },
            new CopyRule { Find = "shop.example", Does = RuleDoes.Group, With = "Orders" });
        Assert.Equal("https://shop.example/4711", entry!.Text);
        Assert.Equal(ClipKind.Link, entry.Kind);
        Assert.Equal("Orders", entry.Group);
    }

    [Theory]
    [InlineData("(", true, RuleDoes.Skip, "")]
    [InlineData("", false, RuleDoes.Skip, "")]
    [InlineData("a", false, RuleDoes.Change, "nonsense")]
    [InlineData("a", false, RuleDoes.Group, " ")]
    public void One_that_can_not_work_says_why_and_never_fits(string find, bool isPattern, RuleDoes does, string with)
    {
        var rule = new CopyRule { Find = find, IsPattern = isPattern, Does = does, With = with };
        Assert.NotNull(Rules.ProblemOf(rule));
        Assert.Equal(Recorded.Kept, Copy("a (", "x", rule).Item1);
    }

    [Fact]
    public void A_pattern_that_takes_forever_is_given_up()
        => Assert.Equal(Recorded.Kept, Copy(new string('a', 5000) + "!", "x", new CopyRule { Find = "^(a+)+$", IsPattern = true }).Item1);

    [Fact]
    public void A_group_never_keeps_a_secret()
    {
        var (result, entry) = Copy("4111 1111 1111 1111", "shop", new CopyRule { App = "shop", Does = RuleDoes.Group, With = "Cards" });
        Assert.Equal(Recorded.KeptAsSecret, result);
        Assert.True(entry!.IsSensitive);
        Assert.False(entry.IsPinned);
    }

    [Fact]
    public void Snippets_ask_and_know_dates()
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try
        {
            var now = new DateTime(2026, 12, 30, 9, 5, 0);
            const string text = "Dear {ask:Name=friend}, see you on {date+3:dd.MM.yyyy} at {time:HH:mm}. {ask:name}, {ASK: Place }! {date:%}{ask}{x}";
            Assert.Equal([new Blank("Name", "friend"), new Blank("Place", "")], SnippetText.Blanks(text));
            Assert.Equal("Dear {date}, see you on 02.01.2027 at 09:05. {date}, Rome! {date:%}{ask}{x}", SnippetText.FillIn(text, now, null, new Dictionary<string, string> { ["name"] = "{date}", ["Place"] = "Rome" }));
            Assert.StartsWith("Dear friend, ", SnippetText.FillIn(text, now, null));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Theory]
    [InlineData("sort", "b\r\na\r\n", "a\r\nb\r\n")]
    [InlineData("unique", "a\nb\na", "a\nb")]
    [InlineData("noempty", "a\n\n \nb", "a\nb")]
    [InlineData("sentence", "HELLO THERE. HOW ARE YOU? V1.2 IS OUT", "Hello there. How are you? V1.2 is out")]
    [InlineData("decode", "a%20b%C3%A9", "a bé")]
    [InlineData("rgb", "#0A7D45", "rgb(10, 125, 69)")]
    [InlineData("hsl", "#0A7D45", "hsl(151, 85%, 26%)")]
    [InlineData("hex", "rgb(10, 125, 69)", "#0A7D45")]
    public void Changes_texts(string how, string text, string expected) => Assert.Equal(expected, Transforms.Find(how)!.Apply(text));

    [Fact]
    public void A_link_keeps_the_name_the_browser_sent()
    {
        var history = History.InMemory();
        ClipEntry Link(string html) => history.Add(new ClipContent([new(ClipFormats.Text, "https://example.com/a"u8.ToArray()), new(ClipFormats.Html, System.Text.Encoding.UTF8.GetBytes(html))]))!;
        Assert.Equal("A page & more", Link("<a href=\"https://example.com/a\">A page &amp; more</a>").PageTitle);
        history.Clear();
        Assert.Null(Link("<a href=\"https://example.com/a\">https://example.com/a</a>").PageTitle);
        history.Clear();
        Assert.Null(Link("<a href=\"https://example.com/a\">example.com/a</a>").PageTitle);
    }
}
