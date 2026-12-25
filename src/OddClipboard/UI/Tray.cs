using OddClipboard.Services;
using OddSnap.Helpers;

namespace OddClipboard.UI;

/// <summary>The icon next to the clock: what it does. How it gets there is up to the system, see the other part.</summary>
internal sealed partial class Tray : IDisposable
{
    private readonly Running _running;
    private bool _isDisposed;
    private bool _isPaused;

    private string Tip => _running.Settings.Current.IsPausedNow ? Parts.T("OddClipboard is paused") : "OddClipboard";

    // Built fresh each time, so the shortcuts, the pause and the language are always current.
    private TrayMenu BuildMenu()
    {
        Theme.Refresh();
        var menu = new TrayMenu();
        var settings = _running.Settings.Current;
        menu.Add(Parts.T("Open clipboard"), settings.OpenKey == 0 ? null : HotkeyFormatter.Format(settings.OpenModifiers, settings.OpenKey), null, () => _running.ShowPicker());
        menu.AddSeparator();
        if (settings.IsPausedNow)
            menu.Add(Parts.T("Resume"), null, null, _running.Resume);
        else
        {
            menu.Add(Parts.T("Pause"), null, null, () => _running.Pause(null));
            menu.Add(Parts.T("Pause for 15 minutes"), null, null, () => _running.Pause(TimeSpan.FromMinutes(15)));
        }

        menu.Add(Parts.T("Forget the last copy"), null, null, _running.ForgetNewest);
        menu.AddSeparator();
        menu.Add(Parts.T("Snippets"), null, null, () => _running.ShowSettings("snippets"));
        menu.Add(Parts.T("Settings"), null, null, () => _running.ShowSettings());
        menu.AddSeparator();
        menu.Add(Parts.T("Quit"), null, null, _running.Quit);
        return menu;
    }
}
