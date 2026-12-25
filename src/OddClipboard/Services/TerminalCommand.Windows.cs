using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace OddClipboard.Services;

/// <summary>The folder with oddclipboard.exe is in the user's Path. Only Setup and the switch in the settings put it there.</summary>
internal static partial class TerminalCommand
{
    private const string Key = "Environment", Value = "Path";

    /// <summary>Never. Windows has a list of folders instead.</summary>
    public static string? FileToChange => null;

    private static void Set(string program, bool on, bool mayChangeFile)
    {
        // A portable copy may be on a stick that is gone tomorrow.
        if (Path.Combine(Path.GetDirectoryName(program)!, "command") is var folder && on && (!File.Exists(Path.Combine(folder, "oddclipboard.exe")) || Updates.IsPortable))
            return;
        using var key = Registry.CurrentUser.CreateSubKey(Key);
        // As it is written, with %NAMES% in it. Read the usual way, those would be lost.
        string now = key.GetValue(Value, "", RegistryValueOptions.DoNotExpandEnvironmentNames) as string ?? "";
        string wanted = Changed(now, folder, on);
        if (wanted == now)
            return;
        var kind = now.Length > 0 ? key.GetValueKind(Value) : RegistryValueKind.ExpandString;
        key.SetValue(Value, wanted, kind is RegistryValueKind.String or RegistryValueKind.ExpandString ? kind : RegistryValueKind.ExpandString);
        // New terminals get it from Explorer, which has to be told.
        SendMessageTimeoutW(0xFFFF, 0x001A, 0, "Environment", 0x0002, 1000, out _);
    }

    /// <summary>The same list with this folder at its end, or without it. Nothing else in it changes.</summary>
    internal static string Changed(string path, string folder, bool on)
    {
        bool IsOurs(string one) => string.Equals(one.Trim().Trim('"').TrimEnd('\\'), folder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        var parts = path.Split(';');
        if (on)
            return parts.Any(IsOurs) ? path : path.Length == 0 || path.EndsWith(';') ? path + folder : path + ";" + folder;
        return parts.Any(IsOurs) ? string.Join(';', parts.Where(one => !IsOurs(one))) : path;
    }

    [DllImport("user32", CharSet = CharSet.Unicode)]
    private static extern nint SendMessageTimeoutW(nint window, uint message, nint w, string l, uint flags, uint milliseconds, out nint result);
}
