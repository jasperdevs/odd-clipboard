using Microsoft.Win32;

namespace OddClipboard.Services;

internal static partial class StartEntry
{
    private const string Key = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";

    internal static string? Program => Environment.ProcessPath;

    private static void Set(string program, bool on)
    {
        using var key = Registry.CurrentUser.CreateSubKey(Key);
        if (on)
            key.SetValue(AppInfo.Name, $"\"{program}\" {BackgroundArgument}");
        else
            key.DeleteValue(AppInfo.Name, throwOnMissingValue: false);
    }
}
