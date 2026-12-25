using System.Globalization;

namespace OddClipboard.Commands;

public enum KeyProblem { InEveryApp, UsedHere }

/// <summary>Shortcuts as people write them, "Ctrl+Shift+V", from and to the numbers in the settings.</summary>
public static class KeyNames
{
    private const uint Alt = 1, Control = 2, Shift = 4, Windows = 8;

    private static readonly (string Name, uint Key)[] Named =
    [
        ("Space", 0x20), ("Enter", 0x0D), ("Tab", 0x09), ("Esc", 0x1B), ("Backspace", 0x08), ("Insert", 0x2D), ("Delete", 0x2E), ("Home", 0x24), ("End", 0x23),
        ("PageUp", 0x21), ("PageDown", 0x22), ("Left", 0x25), ("Up", 0x26), ("Right", 0x27), ("Down", 0x28), ("PrintScreen", 0x2C), ("Pause", 0x13),
        ("`", 0xC0), ("-", 0xBD), ("=", 0xBB), (",", 0xBC), (".", 0xBE), ("/", 0xBF), (";", 0xBA), ("'", 0xDE), ("[", 0xDB), ("\\", 0xDC), ("]", 0xDD)
    ];

    public static string Format(uint modifiers, uint key)
    {
        if (key == 0)
            return "none";
        var parts = new List<string>();
        if ((modifiers & Windows) != 0)
            parts.Add(OperatingSystem.IsWindows() ? "Win" : OperatingSystem.IsMacOS() ? "Cmd" : "Super");
        if ((modifiers & Control) != 0)
            parts.Add("Ctrl");
        if ((modifiers & Alt) != 0)
            parts.Add(OperatingSystem.IsMacOS() ? "Option" : "Alt");
        if ((modifiers & Shift) != 0)
            parts.Add("Shift");
        parts.Add(key is >= 'A' and <= 'Z' or >= '0' and <= '9' ? ((char)key).ToString()
            : key is >= 0x70 and <= 0x87 ? "F" + (key - 0x6F)
            : Named.FirstOrDefault(one => one.Key == key).Name ?? "0x" + key.ToString("X2", CultureInfo.InvariantCulture));
        return string.Join('+', parts);
    }

    /// <summary>
    /// Copying, pasting, saving, and the like, which every program has on the same keys. A shortcut of this app comes first,
    /// so nobody could copy anymore. On a Mac Ctrl stands for Cmd here, and these are the same there.
    /// </summary>
    public static bool IsInEveryApp(uint modifiers, uint key) =>
        modifiers == Control && key is 'A' or 'C' or 'F' or 'N' or 'O' or 'P' or 'S' or 'T' or 'V' or 'W' or 'X' or 'Y' or 'Z' or 0x0D or 0x09 or 0x08 or 0x25 or 0x27 or 0x24 or 0x23 || modifiers == Alt && key is 0x73 or 0x09;

    /// <summary>What is wrong with these keys for one of the shortcuts in the settings, or null.</summary>
    /// <param name="own">What these keys are for, as in <see cref="Settings.ShortcutKeys"/>. Empty for a snippet.</param>
    public static KeyProblem? ProblemOf(Settings settings, string own, uint modifiers, uint key) => key == 0 ? null
        : IsInEveryApp(modifiers, key) ? KeyProblem.InEveryApp
        : settings.ShortcutKeys.Any(one => one.Name != own && (one.Modifiers, one.Key) == (modifiers, key)) ? KeyProblem.UsedHere
        : null;

    /// <summary>Null when it is no shortcut. "none" is (0, 0).</summary>
    public static (uint Modifiers, uint Key)? Parse(string text)
    {
        if (text.Trim().Equals("none", StringComparison.OrdinalIgnoreCase))
            return (0, 0);
        uint modifiers = 0, key = 0;
        foreach (var part in text.Split('+', StringSplitOptions.TrimEntries))
        {
            if (key != 0)
                return null; // nothing comes after the key
            uint modifier = part.ToLowerInvariant() switch
            {
                "ctrl" or "control" => Control,
                "alt" or "option" or "opt" => Alt,
                "shift" => Shift,
                "win" or "windows" or "super" or "cmd" or "command" or "meta" => Windows,
                _ => 0
            };
            if (modifier != 0)
                modifiers |= modifier;
            else if (part.Length == 1 && char.ToUpperInvariant(part[0]) is >= 'A' and <= 'Z' or >= '0' and <= '9')
                key = char.ToUpperInvariant(part[0]);
            else if (part.Length is 2 or 3 && part[0] is 'f' or 'F' && uint.TryParse(part.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out uint number) && number is >= 1 and <= 24)
                key = 0x6F + number;
            else if (Named.FirstOrDefault(one => one.Name.Equals(part, StringComparison.OrdinalIgnoreCase)) is { Key: > 0 } named)
                key = named.Key;
            else
                return null;
        }

        // Without one of these every V anywhere would open the window.
        return key != 0 && ((modifiers & (Control | Alt | Windows)) != 0 || key is >= 0x70 and <= 0x87) ? (modifiers, key) : null;
    }
}
