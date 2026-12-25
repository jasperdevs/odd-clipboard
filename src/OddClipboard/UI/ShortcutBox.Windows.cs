using TextBox = System.Windows.Controls.TextBox;

namespace OddClipboard.UI;

internal static partial class ShortcutBox
{
    static partial void Attach(TextBox box) => OddSnap.UI.WindowsShortcutRecording.Attach(box);

    static partial void StayNear(TextBox box)
    {
        if (box.Parent is not System.Windows.Controls.Panel around)
            return;
        around.FocusVisualStyle = null;
        System.Windows.Input.KeyboardNavigation.SetIsTabStop(around, false);
        around.Focusable = true;
        around.Focus();
    }
}
