using System.IO;

namespace OddClipboard.Services;

/// <summary>Where OddClipboard keeps its settings, its history and its log.</summary>
internal static class AppPaths
{
    private const string Name = "OddClipboard";
    private static string? _data;

    /// <summary>For tests and for a portable copy: everything goes into this folder instead.</summary>
    public static string? Override { get; set; } = Environment.GetEnvironmentVariable("ODDCLIPBOARD_DATA") is { Length: > 0 } folder ? folder : null;

    public static string Data => Override ?? (_data ??= Find());

    public static string SettingsFile => Path.Combine(Data, "settings.json");

    private static string Find()
    {
        // The portable ZIP keeps everything beside the program, so it can live on a USB stick.
        try
        {
            if (Velopack.Locators.VelopackLocator.IsCurrentSet && Velopack.Locators.VelopackLocator.Current is { CurrentlyInstalledVersion: not null, IsPortable: true, RootAppDir: { } root })
                return Path.Combine(root, Name + " Data");
        }
        catch (Exception)
        {
            // Not started through the installer (development, tests).
        }

        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), Name);
    }
}
