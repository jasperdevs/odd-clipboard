using OddClipboard.Services;
using Xunit;

namespace OddClipboard.Desktop.Tests;

/// <summary>In a home folder of their own. Nothing here touches the real one.</summary>
public sealed class TerminalTests : IDisposable
{
    private readonly string _home = Directory.CreateTempSubdirectory("oddclipboard-home-").FullName;
    private string In(params string[] parts) => Path.Combine([_home, .. parts]);
    public void Dispose() => Directory.Delete(_home, recursive: true);

    [Fact]
    public void The_file_of_the_shell_is_known()
    {
        if (!OperatingSystem.IsWindows()) // its paths have a colon, which divides them elsewhere
            Assert.Null(TerminalCommand.FindFileToChange(_home, "/usr/bin:" + In(".local", "bin"), "/bin/zsh", true));
        Assert.Equal(In(".zprofile"), TerminalCommand.FindFileToChange(_home, "/usr/bin", "/bin/zsh", true));
        Assert.Equal(In(".bash_profile"), TerminalCommand.FindFileToChange(_home, "/usr/bin", "/bin/bash", true));
        Assert.Equal(In(".zshrc"), TerminalCommand.FindFileToChange(_home, "/usr/bin", "/usr/bin/zsh", false));
        Assert.Equal(In(".bashrc"), TerminalCommand.FindFileToChange(_home, "/usr/bin", "/bin/bash", false));
        Assert.Equal(In(".config", "fish", "conf.d", "oddclipboard.fish"), TerminalCommand.FindFileToChange(_home, "/usr/bin", "/usr/bin/fish", false));
        File.WriteAllText(In(".bashrc"), "PATH=~/.local/bin:$PATH\n");
        Assert.Null(TerminalCommand.FindFileToChange(_home, "/usr/bin", "/bin/bash", false));
    }

    [Fact]
    public void A_line_is_added_and_taken_out_and_the_rest_stays()
    {
        const string mine = "alias a=b\nexport X=1";
        File.WriteAllText(In(".bashrc"), mine);
        TerminalCommand.Add(In(".bashrc"));
        TerminalCommand.Add(In(".config", "fish", "conf.d", "oddclipboard.fish"));
        Assert.Contains("alias a=b\nexport X=1\n# Added by OddClipboard", File.ReadAllText(In(".bashrc")));
        Assert.Null(TerminalCommand.FindFileToChange(_home, "/usr/bin", "/bin/bash", false));
        TerminalCommand.SetLink("/opt/app", false, _home);
        Assert.Equal(mine + "\n", File.ReadAllText(In(".bashrc")));
        Assert.False(File.Exists(In(".config", "fish", "conf.d", "oddclipboard.fish")));
    }

    [Fact]
    public void The_link_follows_the_app_and_never_replaces_something_else()
    {
        if (OperatingSystem.IsWindows())
            return; // Windows wants a right for links, and OddClipboard makes none there.
        string link = In(".local", "bin", "oddclipboard");
        TerminalCommand.SetLink("/opt/one", true, _home);
        TerminalCommand.SetLink("/opt/two", true, _home);
        Assert.Equal("/opt/two", new FileInfo(link).LinkTarget);
        TerminalCommand.SetLink("/opt/two", false, _home);
        Assert.Null(new FileInfo(link).LinkTarget);
        File.WriteAllText(link, "somebody else's");
        Assert.Throws<IOException>(() => TerminalCommand.SetLink("/opt/one", true, _home));
        TerminalCommand.SetLink("/opt/one", false, _home);
        Assert.Equal("somebody else's", File.ReadAllText(link));
    }
}
