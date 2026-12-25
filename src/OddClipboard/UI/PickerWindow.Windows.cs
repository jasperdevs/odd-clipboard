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

    /// <summary>Nobody clicked, and nobody pressed Alt or the Windows key, since this was asked the last time.</summary>
    partial void WasNotAsked(ref bool wasNotAsked)
    {
        wasNotAsked = true;
        // The mouse buttons, Alt, and both Windows keys. All of them, because asking also forgets.
        foreach (int key in (ReadOnlySpan<int>)[1, 2, 4, 5, 6, 0x12, 0x5B, 0x5C])
            wasNotAsked &= GetAsyncKeyState(key) == 0;
    }

    /// <summary>This window is in front again, or the other one that came to the front is gone.</summary>
    partial void IsFrontFree(ref nint other, ref bool isFree)
    {
        nint now = GetForegroundWindow();
        if (other == 0)
            other = now;
        isFree = now == new WindowInteropHelper(this).Handle || other != 0 && !IsWindowVisible(other);
    }

    [DllImport("user32")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32")] private static extern bool IsWindowVisible(nint window);

    [DllImport("user32")] private static extern nint GetForegroundWindow();
    [DllImport("user32")] private static extern bool SetForegroundWindow(nint window);
    [DllImport("user32")] private static extern uint SendInput(uint count, byte[] inputs, int size);
}
