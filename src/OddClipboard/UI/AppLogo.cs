using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OddClipboard.UI;

/// <summary>The logo. assets/logo/make.py draws its files.</summary>
internal static class AppLogo
{
    public static Uri Square { get; } = new("pack://application:,,,/Assets/oddclipboard_square.png", UriKind.Absolute);

    /// <summary>For title bars and the taskbar. The system picks the size it needs.</summary>
    public static BitmapFrame Icon => _icon ??= BitmapFrame.Create(new Uri("pack://application:,,,/Assets/oddclipboard.ico"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
    private static BitmapFrame? _icon;

    /// <summary>Without the tile around it, for showing it inside a window: light on dark, and dark on light.</summary>
    public static ImageSource Picture => Theme.IsDark ? _onDark ??= Load("oddclipboard_on_dark.png") : _onLight ??= Load("oddclipboard_on_light.png");
    private static ImageSource? _onDark, _onLight;

    /// <summary>On its green tile, for the first start.</summary>
    public static ImageSource OnTile => Load("menu-icon.png");

    private static BitmapFrame Load(string name) => BitmapFrame.Create(new Uri("pack://application:,,,/Assets/" + name), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
}
