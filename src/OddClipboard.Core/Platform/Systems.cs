namespace OddClipboard.Platform;

/// <summary>The only place in the engine that asks which system this is.</summary>
public static class Systems
{
    /// <summary>Set to 1 for a clipboard that is nobody's. Nothing is read from or written to the real one then.</summary>
    public const string StandInVariable = "ODDCLIPBOARD_STANDIN";

    public static bool UsesStandIn { get; } = Environment.GetEnvironmentVariable(StandInVariable) is { Length: > 0 } value && value != "0";

    public static IClipboard OpenClipboard()
    {
        if (UsesStandIn)
            return new StandInClipboard();
        if (OperatingSystem.IsWindows())
            return new Windows.WindowsClipboard();
        if (OperatingSystem.IsMacOS())
            return new Mac.MacClipboard();
        if (Linux.WaylandClipboard.Open() is { } wayland)
            return wayland;
        bool isWayland = Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is { Length: > 0 };
        bool isGnome = (Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? "").Contains("GNOME", StringComparison.OrdinalIgnoreCase);
        // An X server that hangs must not hold up the start.
        var opening = Task.Run(Linux.X11Clipboard.Open);
        if (opening.Wait(TimeSpan.FromSeconds(10)) && opening.Result is { } x)
        {
            // GNOME keeps the clipboard of X the same as its own. Others only while a window of X is in front.
            if (isWayland && !isGnome)
                x.SetProblem("This desktop hides copies in other windows from clipboard apps. OddClipboard only sees some of them.");
            return x;
        }

        return new StandInClipboard { Problem = "This desktop doesn't let apps see the clipboard." };
    }

    public static IPaster OpenPaster(IClipboard clipboard, SettingsFile settings)
    {
        if (UsesStandIn || clipboard is StandInClipboard)
            return new StandInPaster();
        if (OperatingSystem.IsWindows())
            return new Windows.WindowsPaster();
        if (OperatingSystem.IsMacOS())
            return new Mac.MacPaster();
        return new Linux.LinuxPaster(clipboard, () => settings.Current.PastePermission, token => settings.Change(all => all.PastePermission = token));
    }

    /// <summary>The apps with a window now, by the names of <see cref="ClipSnapshot.SourceApp"/>. Empty where a program can't know.</summary>
    public static IReadOnlyList<string> OpenApps()
    {
        try
        {
            IEnumerable<string> apps = OperatingSystem.IsWindows() ? Windows.WindowsPaster.OpenApps() : OperatingSystem.IsMacOS() ? Mac.MacPaster.OpenApps() : Linux.X11Clipboard.OpenApps();
            return [.. apps.Where(app => app.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)];
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or DllNotFoundException)
        {
            return [];
        }
    }

    public static IKeyStore OpenKeyStore(string folder) =>
        UsesStandIn ? new FileKeyStore(Path.Combine(folder, "history.key"))
        : OperatingSystem.IsWindows() ? new Windows.WindowsKeyStore(Path.Combine(folder, "history.key"))
        : OperatingSystem.IsMacOS() ? new Mac.MacKeyStore()
        : new Linux.LinuxKeyStore(folder);
}

/// <summary>Presses no keys.</summary>
public sealed class StandInPaster : IPaster
{
    public int Pastes { get; private set; }
    public bool CanPaste { get; set; } = true;
    public PasteTarget FindTarget() => new(0, null, null);
    public void AskForPermission() { }
    public bool? IsAnyModifierDown { get; set; }
    public bool CanType => true;
    public string? Typed { get; private set; }

    public PasteResult Type(string text, PasteTarget target)
    {
        Typed = text;
        return PasteResult.Pasted;
    }

    public PasteResult Paste(PasteTarget target)
    {
        Pastes++;
        return CanPaste ? PasteResult.Pasted : PasteResult.OnlyCopied;
    }
}
