using System.Runtime.InteropServices;
using System.Windows.Interop;
using OddClipboard.UI;
using OddClipboard.WindowTests;
using Xunit;

namespace OddClipboard.Windows.Tests;

public class MessageTests
{
    [Fact]
    public void A_message_can_never_be_given_the_keyboard() => AppThread.Run(() =>
    {
        AppThread.UseLook(true);
        var message = new MessageWindow("Forgotten", "The last copy is gone from the history.", null, null);
        message.Show();
        AppThread.Settle();
        const int Style = -20, NoActivate = 0x08000000;
        Assert.Equal(NoActivate, GetWindowLongW(new WindowInteropHelper(message).Handle, Style) & NoActivate);
        message.Close();
        AppThread.Settle();
    });

    [DllImport("user32")] private static extern int GetWindowLongW(nint window, int what);
}
