using OddClipboard.Cli;

namespace OddClipboard.Tests;

public class CommandLineTests : InFolder
{
    private readonly MemoryKeyStore _keys = new();

    private (int Code, string Output, string Problem) Run(params string[] arguments) => RunWith("", arguments);

    private (int Code, string Output, string Problem) RunWith(string input, params string[] arguments)
    {
        using StringWriter output = new(), problems = new();
        int code = Program.Run([.. arguments, "--folder", Folder], new StringReader(input), output, problems, _keys);
        return (code, output.ToString().Trim(), problems.ToString().Trim());
    }

    [Fact]
    public void It_reads_the_history_while_the_app_has_it_open()
    {
        using var history = History.Open(Folder, _keys);
        history.Add(ClipContent.FromText("Grüße aus Köln"), "notepad.exe");
        var id = history.Add(ClipContent.FromText("second\nline"), "notepad.exe")!.Id;
        history.AddSnippet("Mail", "Kind regards");
        Assert.Contains("second line", Run("list").Output);
        Assert.DoesNotContain("Mail", Run("list").Output);
        Assert.Contains("Mail", Run("snippets").Output);
        Assert.Contains("Grüße", Run("search", "gruse").Output);
        Assert.Equal("second\nline", Run("get", id.ToString()).Output);
    }

    [Fact]
    public void Looking_changes_nothing()
    {
        Assert.Equal(1, Run("list").Code);
        Assert.Empty(Directory.GetFiles(Folder));
        using (var history = History.Open(Folder, _keys))
            history.Add(ClipContent.FromText("one"));
        var other = new MemoryKeyStore();
        other.Save(new byte[32]);
        Assert.Null(History.OpenToRead(Folder, other));
        Assert.Equal("one", Run("get", "1").Output);
    }

    [Fact]
    public void Saving_never_overwrites()
    {
        using (var history = History.Open(Folder, _keys))
            history.Add(ClipContent.FromText("new"));
        string file = Path.Combine(Folder, "out.txt");
        Assert.Equal(0, Run("get", "1", "--save", file).Code);
        Assert.Equal("new", File.ReadAllText(file));
        File.WriteAllText(file, "mine");
        Assert.Equal(1, Run("get", "1", "--save", file).Code);
        Assert.Equal("mine", File.ReadAllText(file));
    }

    [Fact]
    public void Texts_can_be_changed_and_checked()
    {
        Assert.Equal("HELLO", RunWith("hello", "change", "upper").Output);
        Assert.Equal("https://example.com/a?id=1", Run("change", "cleanlinks", "https://example.com/a?id=1&utm_source=x").Output);
        Assert.Equal("card number", RunWith("4111 1111 1111 1111\n", "secret").Output);
        Assert.Equal(1, RunWith("not json", "change", "json").Code);
        Assert.Equal(1, Run("nonsense").Code);
    }
}
