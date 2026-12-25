using System.Runtime.InteropServices;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Interop;
using ListBox = System.Windows.Controls.ListBox;

namespace OddClipboard.UI;

internal sealed partial class PickerWindow
{
    static partial void SayAloud(TextBlock text) => UIElementAutomationPeer.CreatePeerForElement(text)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);

    static partial void ScrollByPixels(ListBox list) => ScrollViewer.SetCanContentScroll(list, false);

    /// <summary>
    /// After a shortcut Windows lets the window come to the front. After a command from somewhere else it may only show it, and
    /// what is typed would go to the program below. Whoever made the last input may take the keyboard, and a mouse that moves
    /// by nothing is one.
    /// </summary>
    partial void TakeKeyboard()
    {
        nint window = new WindowInteropHelper(this).Handle;
        if (Platform.Systems.UsesStandIn || GetForegroundWindow() == window)
            return;
        SendInput(1, new byte[nint.Size == 8 ? 40 : 28], nint.Size == 8 ? 40 : 28);
        SetForegroundWindow(window);
        Activate();
    }

    partial void IsInFront(ref bool isInFront) => isInFront = GetForegroundWindow() == new WindowInteropHelper(this).Handle;

    [DllImport("user32")] private static extern nint GetForegroundWindow();
    [DllImport("user32")] private static extern bool SetForegroundWindow(nint window);
    [DllImport("user32")] private static extern uint SendInput(uint count, byte[] inputs, int size);
}
