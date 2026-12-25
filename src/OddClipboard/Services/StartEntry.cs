namespace OddClipboard.Services;

/// <summary>Starts OddClipboard when the user signs in. Each system has its own place for that, see the other part.</summary>
internal static partial class StartEntry
{
    /// <summary>Says that nobody is waiting for a window.</summary>
    public const string BackgroundArgument = "--background";

    /// <summary>A copy from a build folder must not take over what belongs to the installed one.</summary>
    internal static bool IsDevelopmentCopy(string program) =>
        program.Replace('\\', '/') is var path && (path.Contains("/bin/Debug/", StringComparison.OrdinalIgnoreCase) || path.Contains("/bin/Release/", StringComparison.OrdinalIgnoreCase) || path.Contains("/obj/", StringComparison.OrdinalIgnoreCase));

    /// <summary>Null when it worked, or what the system said.</summary>
    public static string? TrySet(bool on)
    {
        try
        {
            if (Program is { Length: > 0 } program && !IsDevelopmentCopy(program) && !Platform.Systems.UsesStandIn)
                Set(program, on);
            return null;
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            Log.Error("start-entry", ex);
            return ex.Message;
        }
    }
}
