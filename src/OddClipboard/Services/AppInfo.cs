using System.Diagnostics;
using System.Reflection;

namespace OddClipboard.Services;

internal static class AppInfo
{
    public const string Name = "OddClipboard";
    public const string Repository = "https://github.com/jasperdevs/odd-clipboard";
    public const string Website = "https://jasperdevs.github.io/odd-clipboard/";
    public const string Family = "https://getoddsnap.com/";
    /// <summary>One for all apps of the family.</summary>
    public const string Discord = "https://discord.gg/SbqR2C2wBC";

    /// <summary>From Directory.Build.props, the one place that has it.</summary>
    public static Version Number { get; } = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0);
    public static string Version { get; } = $"{Number.Major}.{Number.Minor}.{Math.Max(Number.Build, 0)}";

    /// <summary>Opens an address or a folder with the program the system has for it.</summary>
    public static void Open(string address)
    {
        try
        {
            using var _ = Process.Start(new ProcessStartInfo(address) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or System.IO.IOException or PlatformNotSupportedException)
        {
            Log.Error("app.open", ex);
        }
    }
}
