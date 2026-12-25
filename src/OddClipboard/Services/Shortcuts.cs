namespace OddClipboard.Services;

/// <summary>Shortcuts that work in every program. How they are taken is up to the system, see the other part.</summary>
internal sealed partial class Shortcuts : IDisposable
{
    public const string Show = "show", Plain = "plain", Previous = "previous";

    // As Windows counts them: 1 Alt, 2 Ctrl, 4 Shift, 8 the Windows key. OddSnap reads Ctrl as Cmd on a Mac.
    internal const uint Alt = 1, Control = 2, Shift = 4, Windows = 8, V = 0x56;

    /// <summary>
    /// The keys someone already knows for this. On Windows that is Win+V, which OddClipboard takes over while it runs.
    /// Cmd+Shift+V and Ctrl+Alt+V are free on the other systems.
    /// </summary>
    public static (uint Modifiers, uint Key) Usual { get; } =
        OperatingSystem.IsWindows() ? (Windows, V) : OperatingSystem.IsMacOS() ? (Control | Shift, V) : (Control | Alt, V);

    /// <summary>Takes a shortcut, or gives it back when the key is 0. False when another program has it.</summary>
    public bool Set(string name, uint modifiers, uint key, Action pressed)
    {
        Remove(name);
        return key == 0 || Platform.Systems.UsesStandIn || Take(name, modifiers, key, pressed);
    }
}
