using System.IO;
using Avalonia.Controls;
using OddClipboard.Services;
using SkiaSharp;
using AvaloniaTray = Avalonia.Controls.TrayIcon;

namespace OddClipboard.UI;

/// <summary>In the menu bar on macOS, and in the panel on Linux, with the menu of the system. After OddSnap's TrayIcon.</summary>
internal sealed partial class Tray
{
    private readonly AvaloniaTray _icon = new();
    private readonly NativeMenu _menu = new();
    private bool? _isDark;

    public Tray(Running running)
    {
        _running = running;
        MacOSProperties.SetIsTemplateIcon(_icon, true);
        _icon.Clicked += (_, _) => _running.ShowPicker();
        _icon.Menu = _menu;
        // Asked for right before it opens, where the system says so. It is also kept up to date for the ones that don't.
        _menu.NeedsUpdate += (_, _) => BuildMenu().PutInto(_menu);
        Refresh();
        _icon.IsVisible = true;
        // It only exists as one of the application.
        AvaloniaTray.SetIcons(Avalonia.Application.Current!, [_icon]);
        OddSnap.Toolkit.Desktop.Current.LookChanged += LookChanged;
    }

    public void Refresh()
    {
        if (_isDisposed)
            return;
        _icon.ToolTipText = Tip;
        BuildMenu().PutInto(_menu);
        // The menu bar of macOS colors it by itself. The panel of GNOME is always dark.
        bool dark = OddSnap.Toolkit.Desktop.Current.IsDark || (Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? "").Contains("GNOME", StringComparison.OrdinalIgnoreCase);
        bool paused = _running.Settings.Current.IsPausedNow;
        if (_icon.Icon is not null && _isDark == dark && _isPaused == paused)
            return;
        (_isDark, _isPaused) = (dark, paused);
        _icon.Icon = Draw(dark && !OperatingSystem.IsMacOS() ? SKColors.White : SKColors.Black, paused);
    }

    /// <summary>A message in the notifications of the system.</summary>
    public void Say(string title, string text)
    {
        if (!_isDisposed && !Platform.Systems.UsesStandIn)
            OddSnap.Toolkit.Desktop.Current.Notify(title, text);
    }

    private void LookChanged() => System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
    {
        Theme.OnSystemThemeChanged();
        Refresh();
    });

    /// <summary>The logo in one color. Fainter, with two bars, while nothing is kept.</summary>
    private static WindowIcon Draw(SKColor color, bool paused)
    {
        const int size = 64;
        using var stream = System.Windows.Application.GetResourceStream(AppLogo.Square).Stream;
        using var logo = SKImage.FromEncodedData(stream);
        using var surface = SKSurface.Create(new SKImageInfo(size, size, SKColorType.Rgba8888, SKAlphaType.Premul));
        using var tint = new SKPaint { IsAntialias = true, ColorFilter = SKColorFilter.CreateBlendMode(paused ? color.WithAlpha(140) : color, SKBlendMode.SrcIn) };
        surface.Canvas.DrawImage(logo, new SKRect(0, 0, size, size), new SKSamplingOptions(SKCubicResampler.Mitchell), tint);
        if (paused)
        {
            using var clear = new SKPaint { BlendMode = SKBlendMode.Clear };
            using var bars = new SKPaint { Color = color };
            surface.Canvas.DrawRect(34, 32, 30, 32, clear);
            surface.Canvas.DrawRect(40, 38, 8, 26, bars);
            surface.Canvas.DrawRect(54, 38, 8, 26, bars);
        }

        using var picture = surface.Snapshot();
        using var data = picture.Encode(SKEncodedImageFormat.Png, 100);
        return new WindowIcon(new MemoryStream(data.ToArray()));
    }

    public void Dispose()
    {
        if (_isDisposed)
            return;
        _isDisposed = true;
        OddSnap.Toolkit.Desktop.Current.LookChanged -= LookChanged;
        _icon.IsVisible = false;
        AvaloniaTray.GetIcons(Avalonia.Application.Current!)?.Remove(_icon);
        _icon.Dispose();
    }
}
