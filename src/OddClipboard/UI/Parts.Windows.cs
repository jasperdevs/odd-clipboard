using Wpf.Ui.Controls;

namespace OddClipboard.UI;

/// <summary>A window without the title bar of the system. On Windows the shared window frame does that for every window.</summary>
internal abstract class BareWindow : System.Windows.Window;

internal static class PartsForThisSystem
{
    public const bool MenusHaveKeys = true;

    public static ElementPlacement ToLabelPosition(this string side) => Enum.Parse<ElementPlacement>(side);
}
