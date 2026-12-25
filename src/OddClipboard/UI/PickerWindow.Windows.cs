using System.Windows.Automation.Peers;
using System.Windows.Controls;
using ListBox = System.Windows.Controls.ListBox;

namespace OddClipboard.UI;

internal sealed partial class PickerWindow
{
    static partial void SayAloud(TextBlock text) => UIElementAutomationPeer.CreatePeerForElement(text)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);

    static partial void ScrollByPixels(ListBox list) => ScrollViewer.SetCanContentScroll(list, false);
}
