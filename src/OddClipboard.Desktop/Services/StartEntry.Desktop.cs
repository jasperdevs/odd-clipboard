using System.IO;
using System.Reflection;
using System.Security;

namespace OddClipboard.Services;

/// <summary>A LaunchAgent on macOS, and an entry in the autostart folder on Linux. After OddSnap's UninstallService.</summary>
internal static partial class StartEntry
{
    internal const string Id = "com.jasperdevs.oddclipboard";

    /// <summary>An AppImage unpacks itself somewhere else every time, so that is the image itself.</summary>
    internal static string? Program => Environment.GetEnvironmentVariable("APPIMAGE") is { Length: > 0 } image ? image : Environment.ProcessPath;

    private static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    private static string DataHome => FromEnvironment("XDG_DATA_HOME", ".local/share");
    private static string ConfigHome => FromEnvironment("XDG_CONFIG_HOME", ".config");
    private static string FromEnvironment(string name, string usual) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } folder ? folder : Path.Combine(Home, usual);

    private static string StartupFile => OperatingSystem.IsMacOS()
        ? Path.Combine(Home, "Library", "LaunchAgents", Id + ".plist")
        : Path.Combine(ConfigHome, "autostart", Id + ".desktop");

    private static void Set(string program, bool on)
    {
        if (on)
            WriteIfChanged(StartupFile, OperatingSystem.IsMacOS() ? LaunchAgent(program) : DesktopEntry(program, startup: true));
        else if (File.Exists(StartupFile)) // on a new system there is not even the folder
            File.Delete(StartupFile);
    }

    /// <summary>
    /// An AppImage is not in the menu by itself. The entry is also how the desktop knows the name and the icon of the
    /// program that asks for a shortcut.
    /// </summary>
    public static void AddToMenu()
    {
        if (!OperatingSystem.IsLinux() || Program is not { Length: > 0 } program || IsDevelopmentCopy(program))
            return;
        try
        {
            string icon = Path.Combine(DataHome, "icons", "hicolor", "512x512", "apps", Id + ".png");
            if (Assembly.GetExecutingAssembly().GetManifestResourceStream("Assets/menu-icon.png") is { } picture)
            {
                using (picture)
                {
                    if (!File.Exists(icon) || new FileInfo(icon).Length != picture.Length)
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(icon)!);
                        using var file = File.Create(icon);
                        picture.CopyTo(file);
                    }
                }
            }

            WriteIfChanged(Path.Combine(DataHome, "applications", Id + ".desktop"), DesktopEntry(program, startup: false));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning("menu-entry", ex.Message);
        }
    }

    internal static string DesktopEntry(string program, bool startup)
    {
        // As the desktop entry specification wants it: in quotes, and those characters escaped for the text and once more.
        string quoted = "\"" + program.Replace("\\", "\\\\\\\\").Replace("\"", "\\\\\"").Replace("`", "\\\\`").Replace("$", "\\\\$").Replace("%", "%%") + "\"";
        return $"""
            [Desktop Entry]
            Type=Application
            Name=OddClipboard
            Comment=Everything you copy stays available
            Exec={quoted}{(startup ? " " + BackgroundArgument : "")}
            Icon={Id}
            Terminal=false
            Categories=Utility;
            StartupWMClass=OddClipboard
            {(startup ? "X-GNOME-Autostart-enabled=true" : "Keywords=clipboard;copy;paste;history;snippets;")}

            """.ReplaceLineEndings("\n");
    }

    internal static string LaunchAgent(string program) => $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
        <plist version="1.0">
        <dict>
            <key>Label</key>
            <string>{Id}</string>
            <key>ProgramArguments</key>
            <array>
                <string>{SecurityElement.Escape(program)}</string>
                <string>{BackgroundArgument}</string>
            </array>
            <key>RunAtLoad</key>
            <true/>
            <key>ProcessType</key>
            <string>Interactive</string>
        </dict>
        </plist>

        """.ReplaceLineEndings("\n");

    private static void WriteIfChanged(string path, string text)
    {
        if (File.Exists(path) && File.ReadAllText(path) == text)
            return;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }
}
