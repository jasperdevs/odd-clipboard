namespace OddClipboard.Platform.Linux;

/// <summary>Pastes with whatever this desktop allows: X's own way, a keyboard of our own, or after asking the user once.</summary>
internal sealed class LinuxPaster(IClipboard clipboard, Func<string?> permission, Action<string?> keepPermission) : IPaster
{
    private static readonly HashSet<string> Terminals = new(StringComparer.OrdinalIgnoreCase)
    {
        "gnome-terminal", "gnome-terminal-server", "org.gnome.Console", "kgx", "org.gnome.Ptyxis", "ptyxis", "konsole", "xfce4-terminal", "tilix", "terminator", "alacritty", "kitty", "wezterm",
        "org.wezfurlong.wezterm", "foot", "mate-terminal", "lxterminal", "qterminal", "deepin-terminal", "io.elementary.terminal", "ghostty", "com.mitchellh.ghostty", "Guake", "Yakuake", "Tilda"
    };

    private static bool IsWayland => Environment.GetEnvironmentVariable("XDG_SESSION_TYPE") == "wayland" || Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is { Length: > 0 };
    private readonly RemoteKeyboard _remote = new(permission, keepPermission);

    public bool CanPaste => !IsWayland || clipboard is WaylandClipboard { HasKeyboard: true } || _remote.HasPermission;
    public bool? IsAnyModifierDown => !IsWayland && clipboard is X11Clipboard x ? x.IsAnyModifierDown : null;

    /// <summary>Wayland lets nobody type for the user but the desktop itself, and asks for more than pasting needs.</summary>
    public bool CanType => !IsWayland && clipboard is X11Clipboard;

    public PasteResult Type(string text, PasteTarget target) => !IsWayland && clipboard is X11Clipboard x && x.Type(text, target) ? PasteResult.Pasted : PasteResult.OnlyCopied;

    /// <summary>Why it can't. For the log.</summary>
    public string? Problem => _remote.Problem;

    public void AskForPermission() => _ = _remote.OpenAsync();

    /// <summary>Wayland does not say which program is in front, and gives the focus back to it by itself.</summary>
    public PasteTarget FindTarget() => !IsWayland && clipboard is X11Clipboard x ? x.FindTarget() : new PasteTarget(0, null, null);

    public PasteResult Paste(PasteTarget target)
    {
        bool shift = target.App is { } app && Terminals.Contains(app);
        if (!IsWayland)
            return clipboard is X11Clipboard x && x.Press(target, shift) ? PasteResult.Pasted : PasteResult.OnlyCopied;
        // The program before gets the focus when our window is gone, which takes a moment.
        Thread.Sleep(120);
        if (clipboard is WaylandClipboard { HasKeyboard: true } wayland)
            return wayland.Press(shift) ? PasteResult.Pasted : PasteResult.OnlyCopied;
        if (!_remote.HasPermission)
            return PasteResult.OnlyCopied;
        return Task.Run(async () => await _remote.OpenAsync() && await _remote.PressAsync(shift)).Wait(TimeSpan.FromSeconds(5)) && _remote.IsOpen ? PasteResult.Pasted : PasteResult.OnlyCopied;
    }
}
