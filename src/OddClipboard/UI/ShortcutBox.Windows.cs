using TextBox = System.Windows.Controls.TextBox;

namespace OddClipboard.UI;

internal static partial class ShortcutBox
{
    static partial void Attach(TextBox box) => OddSnap.UI.WindowsShortcutRecording.Attach(box);
}
