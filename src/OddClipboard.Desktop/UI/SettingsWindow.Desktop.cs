using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using OddSnap.Toolkit;
using OddSnap.UI;

namespace OddClipboard.UI;

/// <summary>The menu of the window on macOS and Linux. After the file of that name in OddSnap.</summary>
public partial class SettingsWindow : IWindowMenuOwner
{
    // Which pages were open, and which of these is open now
    private readonly List<int> _visited = [];
    private int _visit = -1;
    private bool? _isRightToLeft;
    private (object Picture, byte[] Png)? _menuLogo;

    private List<RadioButton> MenuPages => [.. NavItems.Children.OfType<RadioButton>()];

    partial void MenuChanged()
    {
        if (Look.SystemMenuWidth == 0 || !IsLoaded || new System.Windows.Interop.WindowInteropHelper(this).Handle is not (not 0 and var window))
            return;
        int open = MenuPages.FindIndex(page => page.IsChecked == true);
        if (_visit < 0 || _visited[_visit] != open)
        {
            _visited.RemoveRange(_visit + 1, _visited.Count - _visit - 1);
            _visited.Add(open);
            _visit++;
        }

        var items = new List<WindowMenuItem>();
        bool newGroup = false;
        foreach (UIElement child in NavItems.Children)
        {
            if (child is RadioButton page)
                items.Add(new WindowMenuItem((string)page.Tag, page.Content as string ?? "", newGroup));
            newGroup = child is not RadioButton;
        }

        OddSnap.Toolkit.Desktop.Current.SetMenu(window, new WindowMenu(this, items)
        {
            Chosen = open,
            Title = PageTitleText.Text,
            AppName = "OddClipboard",
            AppVersion = SidebarVersionText.Text,
            AppPicture = MenuLogo(),
            Search = SettingsSearchBox.Text,
            SearchHint = SettingsSearchBox.PlaceholderText,
            CanGoBack = _visit > 0,
            CanGoForward = _visit < _visited.Count - 1,
            IsDark = Theme.IsDark
        });
    }

    private byte[] MenuLogo()
    {
        var picture = AppLogo.Picture;
        if (_menuLogo is not { } last || !ReferenceEquals(last.Picture, picture))
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create((BitmapSource)picture));
            using var png = new System.IO.MemoryStream();
            encoder.Save(png);
            _menuLogo = last = (picture, png.ToArray());
        }

        return last.Png;
    }

    void IWindowMenuOwner.Open(int item)
    {
        SettingsSearchPopup.IsOpen = false;
        MenuPages[item].IsChecked = true;
    }

    void IWindowMenuOwner.Go(bool back)
    {
        int visit = _visit + (back ? -1 : 1);
        if (visit < 0 || visit >= _visited.Count)
            return;
        _visit = visit;
        ((IWindowMenuOwner)this).Open(_visited[visit]);
    }

    void IWindowMenuOwner.Search(string text) => SettingsSearchBox.Text = text;

    bool IWindowMenuOwner.SearchKey(MenuKey key)
    {
        var results = SettingsSearchResults;
        if (!SettingsSearchPopup.IsOpen || results.Items.Count == 0)
            return false;
        switch (key)
        {
            case MenuKey.Escape:
                SettingsSearchPopup.IsOpen = false;
                return false; // and the box empties itself
            case MenuKey.Enter:
                Dispatcher.BeginInvoke(OpenFound);
                return true;
            default:
                results.SelectedIndex = Math.Clamp(results.SelectedIndex + (key == MenuKey.Down ? 1 : -1), 0, results.Items.Count - 1);
                (results.SelectedItem as ListBoxItem)?.BringIntoView();
                return true;
        }
    }

    /// <summary>The room for the menu of the system, with our search box where the one of the system is: the results open below it.</summary>
    private void MakeRoomForSystemMenu()
    {
        double scale = UiScale.Current;
        MinWidth = Look.SystemMenuWidth + 484 * scale;
        SidebarPane.Width = Look.SystemMenuWidth / scale;
        SidebarPane.Padding = new Thickness(10 / scale, 60 / scale, 10 / scale, 0);
        Grid.SetRow(SidebarPane, 0);
        Grid.SetRowSpan(SidebarPane, 2);
        PutSearchFirst();
        // The toolbar has the same height at every scale. The page begins 8 below it, and 48 of that is its own.
        ((Grid)TitleStrip.Parent!).RowDefinitions[0].Height = new GridLength(Math.Max(0, 60 / scale - 48));
        TitleText.Visibility = PageTitleText.Visibility = Visibility.Collapsed;
    }

    /// <summary>A Mac has the search under the three buttons of the window, and the name of the app below it.</summary>
    private void PutSearchFirst()
    {
        var search = (Grid)SettingsSearchBox.Parent!;
        foreach (UIElement part in ((Grid)search.Parent!).Children)
            if (Grid.GetRow(part) < 2)
                Grid.SetRow(part, ReferenceEquals(part, search) ? 0 : 1);
    }

    partial void HideWhatIsNotHere()
    {
        if (!SystemLook.IsMac)
            return;
        GeneralTab.Tag = "\uE713"; // the gear that General has on a Mac
        PutSearchFirst();
    }

    /// <summary>
    /// In macOS 26 it is a panel with some room around it. Before and after, it is the left side of the window, as in GNOME. The
    /// buttons of a Mac are on it, those of GNOME are over the page, and the title of the page says where one is.
    /// </summary>
    partial void PutSidebarOnGlass(bool narrow)
    {
        if (OddSnap.Toolkit.Desktop.Current.IsRightToLeft is { } rightToLeft && rightToLeft != _isRightToLeft)
            OddSnap.Services.LocalizationService.KeepSides((Grid)SidebarPane.Parent!, (_isRightToLeft = rightToLeft).Value);
        if (Look.SystemMenuWidth > 0)
        {
            MakeRoomForSystemMenu();
            return;
        }

        var glass = OddSnap.Toolkit.Desktop.Current.Glass;
        if (SystemLook.IsMac && glass == GlassKind.None)
            return;
        bool panel = glass == GlassKind.Liquid && !OperatingSystem.IsMacOSVersionAtLeast(27);
        SidebarPane.SetResourceReference(Border.BackgroundProperty, "SidebarBackgroundBrush");
        SidebarPane.CornerRadius = new CornerRadius(panel ? 18 : 0);
        SidebarPane.Margin = new Thickness(panel ? 8 : 0);
        Grid.SetRow(SidebarPane, narrow ? 1 : 0);
        Grid.SetRowSpan(SidebarPane, narrow ? 1 : 2);
        SidebarPane.Padding = new Thickness(10, narrow || !SystemLook.IsMac ? 10 : panel ? 46 : glass == GlassKind.Liquid ? 52 : 40, 10, 0);
        // The page beside the menu starts next to the window buttons, a narrow one below them.
        ((Grid)TitleStrip.Parent!).RowDefinitions[0].Height = new GridLength(narrow ? OddSnapWindowChrome.TitleBarHeight : 14);
        System.Windows.Controls.Panel.SetZIndex(TitleStrip, 22);
        TitleText.Visibility = narrow ? Visibility.Visible : Visibility.Collapsed;
    }
}
