namespace OddClipboard.Services;

/// <summary>
/// Makes "oddclipboard" work in a new terminal, without admin rights. Each system has its own way, see the other part. It
/// can be turned off in the settings, and leaves nothing behind then.
/// </summary>
internal static partial class TerminalCommand
{
    /// <summary>Null when it worked, or why not. A file of the shell is only changed after somebody asked for that.</summary>
    public static string? TrySet(bool on, bool mayChangeFile = false)
    {
        try
        {
            if (StartEntry.Program is { Length: > 0 } program && !StartEntry.IsDevelopmentCopy(program) && !Platform.Systems.UsesStandIn)
                Set(program, on, mayChangeFile);
            return null;
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            Log.Error("terminal-command", ex);
            return ex.Message;
        }
    }
}
