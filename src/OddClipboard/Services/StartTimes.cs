using System.Diagnostics;

namespace OddClipboard.Services;

/// <summary>How long each part of the start takes, for the log. Only when ODDCLIPBOARD_MEASURE is set, as scripts/*/try.* do.</summary>
internal static class StartTimes
{
    private static readonly bool Measures = Environment.GetEnvironmentVariable("ODDCLIPBOARD_MEASURE") is { Length: > 0 };
    private static string _all = "";

    /// <summary>Milliseconds since the system started this program.</summary>
    public static double Now
    {
        get
        {
            using var me = Process.GetCurrentProcess();
            return (DateTime.Now - me.StartTime).TotalMilliseconds;
        }
    }

    public static string All => _all.Length == 0 ? "" : ":" + _all;

    public static void Reached(string part)
    {
        if (Measures)
            _all += $" {part} {Now:0}";
    }
}
