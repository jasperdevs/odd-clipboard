namespace OddClipboard.UI;

/// <summary>A window without the title bar of the system. The shared window frame knows it by its base.</summary>
internal abstract class BareWindow : OddSnap.UI.WhatsNewWindow;

internal static class PartsForThisSystem
{
    public const bool MenusHaveKeys = false;
    public static string ToLabelPosition(this string side) => side;
}
