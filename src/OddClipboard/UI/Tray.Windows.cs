using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;
using OddClipboard.Services;

namespace OddClipboard.UI;

internal sealed partial class Tray
{
    private readonly NotifyIcon _icon = new();
    private Icon? _picture;
    private bool? _isDark;

    public Tray(Running running)
    {
        _running = running;
        Refresh();
        _icon.Visible = true;
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                _running.ShowPicker();
            else if (e.Button == MouseButtons.Right)
                BuildMenu().ShowAtCursor();
        };
        SystemEvents.UserPreferenceChanged += LookChanged;
    }

    public void Refresh()
    {
        if (_isDisposed)
            return;
        _icon.Text = Tip;
        bool dark = IsTaskbarDark(), paused = _running.Settings.Current.IsPausedNow;
        if (_picture is not null && _isDark == dark && _isPaused == paused)
            return;
        (_isDark, _isPaused) = (dark, paused);
        var old = _picture;
        _icon.Icon = _picture = Draw(dark ? Color.White : Color.Black, paused);
        old?.Dispose();
    }

    /// <summary>A message in the system's own notifications, without its sound.</summary>
    public void Say(string title, string text)
    {
        if (_isDisposed || Platform.Systems.UsesStandIn)
            return;
        try
        {
            // Windows Forms always asks for the sound, so its icon is asked for directly.
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            if (typeof(NotifyIcon).GetField("_window", hidden)?.GetValue(_icon) is NativeWindow { Handle: not 0 } window && typeof(NotifyIcon).GetField("_id", hidden)?.GetValue(_icon) is { } id)
                OddSnap.Native.Shell32.ShowNotification(window.Handle, Convert.ToUInt32(id), title, text);
        }
        catch (Exception ex)
        {
            Log.Warning("tray.say", ex.Message);
        }
    }

    private static bool IsTaskbarDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("SystemUsesLightTheme") is int light)
                return light == 0;
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        return Theme.IsDark;
    }

    /// <summary>The logo in one color, as the other icons there. Fainter, with two bars, while nothing is kept.</summary>
    private static Icon Draw(Color color, bool paused)
    {
        const int size = 64;
        using var stream = Application.GetResourceStream(AppLogo.Square).Stream;
        using var logo = new Bitmap(stream);
        using var picture = new Bitmap(size, size);
        using (var graphics = Graphics.FromImage(picture))
        {
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var tint = new System.Drawing.Imaging.ImageAttributes();
            float part(byte channel) => channel / 255f;
            tint.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix([[0, 0, 0, 0, 0], [0, 0, 0, 0, 0], [0, 0, 0, 0, 0], [0, 0, 0, paused ? 0.55f : 1, 0], [part(color.R), part(color.G), part(color.B), 0, 1]]));
            graphics.DrawImage(logo, new Rectangle(0, 0, size, size), 0, 0, logo.Width, logo.Height, GraphicsUnit.Pixel, tint);
            if (paused)
            {
                graphics.CompositingMode = CompositingMode.SourceCopy;
                graphics.FillRectangle(Brushes.Transparent, 34, 32, 30, 32);
                using var brush = new SolidBrush(color);
                graphics.FillRectangle(brush, 40, 38, 8, 26);
                graphics.FillRectangle(brush, 54, 38, 8, 26);
            }
        }

        var handle = picture.GetHicon();
        try
        {
            using var borrowed = Icon.FromHandle(handle);
            return (Icon)borrowed.Clone();
        }
        finally
        {
            OddSnap.Native.User32.DestroyIcon(handle);
        }
    }

    private void LookChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is UserPreferenceCategory.Color or UserPreferenceCategory.General or UserPreferenceCategory.VisualStyle or UserPreferenceCategory.Accessibility)
            Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                Theme.OnSystemThemeChanged();
                Refresh();
            });
    }

    public void Dispose()
    {
        if (_isDisposed)
            return;
        _isDisposed = true;
        SystemEvents.UserPreferenceChanged -= LookChanged;
        _icon.Visible = false;
        _icon.Dispose();
        _picture?.Dispose();
    }
}
