using System.Windows.Interop;
using OddSnap.Native;

namespace OddClipboard.UI;

internal sealed partial class MessageWindow
{
    /// <summary>
    /// Not taking the keyboard when it appears is not enough. When a window goes away, Windows gives the keyboard to one of
    /// those that are left, and that could be this one while someone types into the history. Its buttons still work.
    /// </summary>
    partial void NeverInFront() => SourceInitialized += (_, _) =>
    {
        nint window = new WindowInteropHelper(this).Handle;
        User32.SetWindowLongA(window, User32.GWL_EXSTYLE, User32.GetWindowLongA(window, User32.GWL_EXSTYLE) | User32.WS_EX_NOACTIVATE);
    };
}
