using OddClipboard.Services;
using Xunit;

namespace OddClipboard.Windows.Tests;

public class TerminalTests
{
    /// <summary>The same two are tested in command/src/talk.rs.</summary>
    [Fact]
    public void The_command_and_the_app_mean_the_same_pipe()
    {
        Assert.Equal(SingleInstance.PipeName(@"c:\users\zoë\appdata\local\oddclipboard"), SingleInstance.PipeName(@"C:\Users\Zoë\AppData\Local\OddClipboard"));
        Assert.Equal("OddClipboard-af63dc4c8601ec8c", SingleInstance.PipeName("a"));
    }

    [Theory]
    [InlineData("", @"C:\App\command")]
    [InlineData(@"C:\A;%USERPROFILE%\bin", @"C:\A;%USERPROFILE%\bin;C:\App\command")]
    [InlineData(@"C:\A;", @"C:\A;C:\App\command")]
    [InlineData(@"C:\A;c:\app\COMMAND\;C:\B", @"C:\A;c:\app\COMMAND\;C:\B")]
    public void The_folder_is_added_once(string before, string after) => Assert.Equal(after, TerminalCommand.Changed(before, @"C:\App\command", true));

    [Theory]
    [InlineData("", "")]
    [InlineData(@"C:\A;;%X%\b;", @"C:\A;;%X%\b;")]
    [InlineData(@"C:\A;C:\App\command;C:\B", @"C:\A;C:\B")]
    [InlineData(@"C:\A;""C:\App\command\""", @"C:\A")]
    public void Only_that_folder_is_taken_out(string before, string after) => Assert.Equal(after, TerminalCommand.Changed(before, @"C:\App\command", false));
}
