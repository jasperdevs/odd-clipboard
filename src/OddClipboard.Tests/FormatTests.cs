using System.Text;
using OddClipboard.Platform.Linux;
using OddClipboard.Platform.Windows;

namespace OddClipboard.Tests;

public class FormatTests
{
    /// <summary>A clipboard of Windows made up from a list.</summary>
    private sealed class Made : WindowsFormats.ISource
    {
        private readonly Dictionary<uint, byte[]> _data = [];
        private readonly List<(uint, string?)> _formats = [];
        public List<uint> Asked { get; } = [];

        public Made(params (object Format, byte[] Data)[] formats)
        {
            uint next = 0xC000;
            foreach (var (format, data) in formats)
            {
                uint id = format as uint? ?? next++;
                _formats.Add((id, format as string));
                _data[id] = data;
            }
        }

        public Made(ClipContent content, bool secret = false) : this([.. WindowsFormats.Write(content, secret).Select(format => ((object?)format.Name ?? format.Id, format.Data))]) { }

        public IReadOnlyList<(uint Id, string? Name)> Formats => _formats;

        public byte[]? Get(uint id, long largest, out bool tooLarge)
        {
            Asked.Add(id);
            var data = _data[id];
            tooLarge = data.Length > largest;
            return tooLarge ? null : data;
        }
    }

    private static byte[] Wide(string text) => Encoding.Unicode.GetBytes(text + "\0");

    private static ClipContent Everything() => new([
        new(ClipFormats.Text, "Grüße 👋\r\nzwei"u8.ToArray()), new(ClipFormats.Html, "<html><body>\r\n<!--StartFragment--><b>Grüße</b> 👋<!--EndFragment-->\r\n</body></html>"u8.ToArray()),
        new(ClipFormats.HtmlSource, "https://example.com/ü"u8.ToArray()), new(ClipFormats.Rtf, "{\\rtf1 x}"u8.ToArray()), new(ClipFormats.Native("win", "Csv"), "a;b"u8.ToArray())]);

    private static void SameAs(ClipContent expected, ClipContent actual) =>
        Assert.Equal(expected.Formats.Select(format => (format.Name, Encoding.UTF8.GetString(format.Data))), actual.Formats.Select(format => (format.Name, Encoding.UTF8.GetString(format.Data))));

    [Fact]
    public void Windows_gets_back_exactly_what_was_copied()
    {
        var back = WindowsFormats.Read(new Made(Everything()), long.MaxValue / 4, false, out bool tooLarge);
        Assert.False(tooLarge);
        SameAs(Everything(), back);
    }

    [Fact]
    public void The_header_of_html_counts_bytes()
    {
        var data = WindowsFormats.WriteHtml("<p>ä</p>", "https://example.com");
        var text = Encoding.UTF8.GetString(data);
        int Offset(string name) => int.Parse(text.AsSpan(text.IndexOf(name + ":") + name.Length + 1, 10));
        Assert.Equal("<p>ä</p>", Encoding.UTF8.GetString(data[Offset("StartFragment")..Offset("EndFragment")]));
        Assert.StartsWith("<html>", Encoding.UTF8.GetString(data[Offset("StartHTML")..Offset("EndHTML")]));
        Assert.Contains("SourceURL:https://example.com\r\n", text);
    }

    [Theory]
    [InlineData("")]
    [InlineData("StartHTML:99999\r\nEndHTML:5")]
    [InlineData("Version:0.9\r\nStartHTML:-1\r\nEndHTML:-1\r\n<b>x</b>")]
    [InlineData("just something")]
    public void Broken_html_is_left_out(string data) => Assert.Null(WindowsFormats.ReadHtml(Encoding.UTF8.GetBytes(data)));

    [Fact]
    public void Html_with_only_a_fragment_works()
    {
        const string head = "Version:0.9\r\nStartHTML:-1\r\nEndHTML:-1\r\nStartFragment:0000000078\r\nEndFragment:0000000086\r\n";
        var data = Encoding.UTF8.GetBytes(head + "<b>x</b>");
        int start = data.Length - 8;
        data = Encoding.UTF8.GetBytes(head.Replace("0000000078", start.ToString("D10")).Replace("0000000086", data.Length.ToString("D10")) + "<b>x</b>");
        Assert.Contains("<!--StartFragment--><b>x</b><!--EndFragment-->", WindowsFormats.ReadHtml(data)!.Value.Html);
    }

    [Fact]
    public void Windows_respects_password_managers()
    {
        Assert.True(WindowsFormats.IsSecret(new Made((WindowsFormats.UnicodeText, Wide("x")), (WindowsFormats.Exclude, [0]))));
        Assert.True(WindowsFormats.IsSecret(new Made((WindowsFormats.ViewerIgnore, []))));
        Assert.True(WindowsFormats.IsSecret(new Made((WindowsFormats.InHistory, [0, 0, 0, 0]))));
        Assert.True(WindowsFormats.IsSecret(new Made((WindowsFormats.InHistory, []))));
        Assert.False(WindowsFormats.IsSecret(new Made((WindowsFormats.InHistory, [1, 0, 0, 0]))));
        Assert.True(WindowsFormats.IsSecret(new Made(ClipContent.FromText("x"), secret: true)));
        Assert.False(WindowsFormats.IsSecret(new Made(ClipContent.FromText("x"))));
    }

    [Fact]
    public void Files_and_pictures_go_through_windows()
    {
        string[] files = OperatingSystem.IsWindows() ? [@"C:\a b\ü.txt", @"\\server\share\x"] : ["/a b/ü.txt", "/x"];
        Assert.Equal(files, WindowsFormats.Read(new Made(ClipContent.FromFiles(files)), 1 << 20, false, out _).Files);
        var picture = new Picture(3, 1, [1, 2, 3, 255, 4, 5, 6, 255, 7, 8, 9, 255]);
        var content = new ClipContent([new(ClipFormats.Png, Png.Write(picture))]);
        SameAs(content, WindowsFormats.Read(new Made(content), 1 << 20, false, out _));
        // From a program that only knows bitmaps.
        var old = WindowsFormats.Read(new Made((WindowsFormats.DeviceIndependentBitmap5, Dib.Write(picture))), 1 << 20, false, out _);
        Assert.Equal(picture.Pixels, Png.Read(old.Get(ClipFormats.Png))!.Pixels);
    }

    [Fact]
    public void Every_path_finds_its_way_back()
    {
        // Each on every system: a history can hold them from anywhere.
        foreach (var path in (string[])[@"C:\a b\ü#1.txt", @"C:\100%41.txt", @"\\server name\share\x", @"\\wsl$\Ubuntu\home\a", @"\\?\C:\very\long", "/a b/ü?.txt", "/100%41.txt", "C:\\"])
            Assert.Equal([path], ClipContent.FromFiles([path]).Files);
        Assert.Equal("file:///C:/a%20b/%C3%BC%231.txt", FileLists.ToAddress(@"C:\a b\ü#1.txt"));
    }

    [Fact]
    public void A_picture_of_text_is_not_even_asked_for()
    {
        var source = new Made((WindowsFormats.UnicodeText, Wide("cell")), (WindowsFormats.DeviceIndependentBitmap, new byte[100]), ("Unknown Format", new byte[10]));
        Assert.Equal([ClipFormats.Text], WindowsFormats.Read(source, 1 << 20, false, out _).Formats.Select(format => format.Name));
        Assert.Equal([WindowsFormats.UnicodeText], source.Asked);
    }

    [Fact]
    public void Too_large_is_said_and_the_rest_is_kept()
    {
        var source = new Made((WindowsFormats.UnicodeText, Wide("small")), ("Rich Text Format", new byte[5000]));
        var content = WindowsFormats.Read(source, 1000, false, out bool tooLarge);
        Assert.True(tooLarge);
        Assert.Equal([ClipFormats.Text], content.Formats.Select(format => format.Name));
        Assert.True(WindowsFormats.Read(new Made((WindowsFormats.UnicodeText, Wide(new string('x', 5000)))), 1000, false, out tooLarge).IsEmpty);
        Assert.True(tooLarge);
    }

    [Fact]
    public void Broken_lists_of_files_are_empty()
    {
        Assert.Empty(WindowsFormats.ReadFiles([1, 2]));
        Assert.Empty(WindowsFormats.ReadFiles([255, 255, 255, 127, .. new byte[30]]));
        Assert.Empty(WindowsFormats.ReadFiles(new byte[20]));
    }

    // Linux

    private static ClipContent ReadLinux(List<(string Name, byte[] Data)> formats) =>
        LinuxFormats.Read([.. formats.Select(format => format.Name)], name => formats.First(format => format.Name == name).Data, 1 << 20);

    [Fact]
    public void Linux_gets_back_exactly_what_was_copied()
    {
        var content = new ClipContent([
            new(ClipFormats.Text, "Grüße"u8.ToArray()), new(ClipFormats.Html, "<b>Grüße</b>"u8.ToArray()), new(ClipFormats.Rtf, "{}"u8.ToArray()), new(ClipFormats.Native("linux", "text/csv"), "a;b"u8.ToArray())]);
        SameAs(content, ReadLinux(LinuxFormats.Write(content, false)));
        // What only another system knows stays out of the way.
        Assert.DoesNotContain(LinuxFormats.Write(Everything(), false), format => format.Name.Contains("Csv"));
    }

    [Fact]
    public void Linux_reads_files_of_gnome_and_html_of_firefox()
    {
        if (!OperatingSystem.IsWindows())
            Assert.Equal(["/tmp/a b"], ReadLinux([("x-special/gnome-copied-files", "cut\nfile:///tmp/a%20b"u8.ToArray())]).Files);
        var wide = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("<b>x</b>")).ToArray();
        Assert.Equal("<b>x</b>", ReadLinux([("text/plain;charset=utf-8", "x"u8.ToArray()), ("text/html", wide)]).Html);
        Assert.Equal("ü", ReadLinux([("STRING", [0xFC])]).Text);
    }

    [Fact]
    public void Linux_respects_password_managers()
    {
        static bool Secret(byte[]? hint) => LinuxFormats.IsSecret([LinuxFormats.Hint], _ => hint);
        Assert.True(Secret("secret"u8.ToArray()));
        Assert.True(Secret("secret\0"u8.ToArray()));
        Assert.True(Secret(null));
        Assert.False(Secret("public"u8.ToArray()));
        Assert.False(LinuxFormats.IsSecret(["text/plain"], _ => null));
    }
}
