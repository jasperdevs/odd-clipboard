using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Velopack;
using Velopack.Sources;

namespace OddClipboard.Services;

/// <summary>
/// Updates from the releases on GitHub. This is the only thing OddClipboard uses the internet for: a plain download of a
/// small file that says which version is the newest. It can be turned off.
/// </summary>
internal static class Updates
{
    // Not GitHub's API, which only allows 60 requests an hour for everyone behind the same address.
    private const string Files = AppInfo.Repository + "/releases/latest/download";

    /// <summary>As named in the release workflow and in scripts/desktop/pack.sh.</summary>
    internal static string Channel { get; } =
        (OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsMacOS() ? "osx" : "linux") + (RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "-arm64" : "-x64");

    /// <summary>Tests and the Actions runners point this at a folder of their own.</summary>
    internal static string? SourceOverride { get; set; } = Environment.GetEnvironmentVariable("ODDCLIPBOARD_UPDATES") is { Length: > 0 } place ? place : null;

    private static UpdateManager Manager() => new(
        SourceOverride is { } place && !place.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? new SimpleFileSource(new DirectoryInfo(place)) : new SimpleWebSource(SourceOverride ?? Files),
        new UpdateOptions { ExplicitChannel = Channel });

    /// <summary>Copies from a build folder and those of a package manager can't replace themselves.</summary>
    public static bool CanInstall
    {
        get
        {
            try { return Manager().IsInstalled; }
            catch (Exception) { return false; }
        }
    }

    /// <summary>The ZIP, which keeps everything beside the app and changes nothing in Windows.</summary>
    public static bool IsPortable
    {
        get
        {
            try { return Manager().IsPortable; }
            catch (Exception) { return true; }
        }
    }

    /// <summary>Starts the uninstaller of Windows' own list of apps. False when this copy was not installed.</summary>
    public static bool Uninstall()
    {
        try
        {
            if (!OperatingSystem.IsWindows() || !Manager().IsInstalled || Velopack.Locators.VelopackLocator.Current.UpdateExePath is not { } updater)
                return false;
            using var _ = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(updater, "uninstall") { UseShellExecute = false, CreateNoWindow = true });
            return true;
        }
        catch (Exception ex)
        {
            Log.Error("uninstall", ex);
            return false;
        }
    }

    /// <summary>Null when this is the newest. Throws when GitHub can't be reached.</summary>
    public static async Task<UpdateInfo?> FindAsync()
    {
        var manager = Manager();
        return manager.IsInstalled ? await manager.CheckForUpdatesAsync().WaitAsync(TimeSpan.FromSeconds(20)).ConfigureAwait(false) : null;
    }

    /// <summary>Downloads it, checks it, and starts the new version in place of this one.</summary>
    public static async Task InstallAsync(UpdateInfo update, Action<int> progress, Action quit, bool restart = true, CancellationToken stop = default)
    {
        var manager = Manager();
        await manager.DownloadUpdatesAsync(update, progress, stop).ConfigureAwait(false);
        manager.WaitExitThenApplyUpdates(update.TargetFullRelease, silent: true, restart: restart, restartArgs: [StartEntry.BackgroundArgument]);
        quit();
    }
}

/// <summary>A heading, or one change with its short label in bold.</summary>
internal sealed record ReleaseNote(string Text, string Label = "", bool IsHeading = false);

/// <summary>What changed in this version, from the changelog that comes with the app. So it needs no internet.</summary>
internal static partial class ReleaseNotes
{
    public static IReadOnlyList<ReleaseNote> Load(string version)
    {
        using var stream = typeof(ReleaseNotes).Assembly.GetManifestResourceStream("CHANGELOG.md");
        if (stream is null)
            return [];
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd(), version);
    }

    /// <summary>The part under "## 0.1.0", up to the next version.</summary>
    internal static IReadOnlyList<ReleaseNote> Parse(string changelog, string version)
    {
        var notes = new List<ReleaseNote>();
        bool inside = false;
        foreach (var line in changelog.Split('\n').Select(line => line.Trim()))
        {
            if (line.StartsWith("## ", StringComparison.Ordinal))
                inside = Regex.IsMatch(line, $@"^## \[?v?{Regex.Escape(version)}\b");
            else if (inside && line.StartsWith("### ", StringComparison.Ordinal))
                notes.Add(new(Plain(line[4..]), IsHeading: true));
            else if (inside && line.Length > 2 && line[0] is '-' or '*' && line[1] == ' ')
                notes.Add(Label().Match(line[2..]) is { Success: true } label
                    ? new(Plain(label.Groups[2].Value), Plain(label.Groups[1].Value))
                    : new(Plain(line[2..])));
        }

        return notes.Exists(note => !note.IsHeading) ? notes : [];
    }

    private static string Plain(string text) => Link().Replace(text, "$1").Replace("`", "").Replace("**", "").Trim();

    [GeneratedRegex(@"\[([^\]]+)\]\([^)]+\)")]
    private static partial Regex Link();

    [GeneratedRegex(@"^\*\*(.+?)\*\*(.*)$")]
    private static partial Regex Label();
}
