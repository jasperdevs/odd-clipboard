using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using OddClipboard.Services;
using OddSnap.Native;
using OddSnap.Services;
using OddSnap.UI;
using OddSnap.UI.Controls;
using ComboBox = System.Windows.Controls.ComboBox;
using Control = System.Windows.Controls.Control;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using RadioButton = System.Windows.Controls.RadioButton;

namespace OddClipboard.UI;

/// <summary>The settings. The frame and the way the menu behaves are those of OddSnap's settings window.</summary>
public partial class SettingsWindow : Window
{
    // As in Windows Settings: when narrow the menu opens over the page, and cards stop growing at 1000.
    private const double NarrowBelowWidth = 760, MaxPageWidth = 1000, PageBottomSpace = 24;

    private readonly Running _running;
    private readonly Dictionary<RadioButton, ScrollViewer> _pages = [];
    private readonly bool _isReady;
    private bool? _narrow;
    private bool _menuOpen, _isDark;
    private RadioButton _current;

    internal SettingsWindow(Running running)
    {
        _running = running;
        InitializeComponent();
        // The icons of Apple that the Toolkit knows have none for these two, and it would show circles.
        if (OperatingSystem.IsMacOS())
            (PrivacyTab.Tag, SnippetsTab.Tag) = ("\uE72E", "\uE8A5");
        _current = GeneralTab;
        WindowReveal.ShowWhenDrawn(this);
        OddSnapWindowChrome.ExtendIntoTitleBar(this);
        SourceInitialized += (_, _) => ApplyFrame();
        SidebarVersionText.Text = "v" + AppInfo.Version;
        HideWhatIsNotHere();
        ApplyColors();
        Theme.Changed += ApplyColors;
        UiScale.Changed += ScaleChanged;
        _ = new SlidingIndicator(NavIndicator, NavItems, System.Windows.Controls.Orientation.Vertical);
        ApplySidebarMode(narrow: false);
        Parts.Read(this);
        Title = Parts.T("OddClipboard Settings");
        TitleText.Text = Parts.T("Settings");
        SettingsSearchBox.PlaceholderText = Parts.T("Find a setting");
        AutomationProperties.SetName(SettingsSearchBox, Parts.T("Search settings"));
        foreach (var tab in NavItems.Children.OfType<RadioButton>())
            tab.Content = Parts.T((string)tab.Content!);
        foreach (var (button, name) in new[] { (MenuButton, "Open menu"), (SearchButton, "Search settings") })
        {
            button.ToolTip = Parts.T(name);
            AutomationProperties.SetName(button, Parts.T(name));
        }

        _isReady = true;
        ShowPage(GeneralTab, animate: false);

        Height = Math.Clamp(WindowPlacement.WorkAreaOf(this).Height * 0.75, 480, 634) * UiScale.Current;
        WindowPlacement.PlaceWhileOpening(this, FitOnScreen);
        SizeChanged += (_, _) => UpdateLayoutForWidth();
        PageHost.SizeChanged += (_, _) => FitPagesToWidth();
        Loaded += (_, _) => MenuChanged();
        Activated += (_, _) =>
        {
            Theme.Refresh();
            if (_isDark != Theme.IsDark)
                ApplyColors();
        };
        // Not the Preview event: a shortcut box that is recording comes first.
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
            {
                if (_narrow == true)
                    SetMenuOpen(true);
                SettingsSearchBox.Focus();
                SettingsSearchBox.SelectAll();
                e.Handled = true;
                return;
            }

            if (e.Key != Key.Escape || !_menuOpen)
                return;
            SetMenuOpen(false);
            e.Handled = true;
        };
        _running.History.Changed += HistoryChanged;
        _running.Settings.Changed += SettingsChanged;
        _running.Sync.Changed += SharingChanged;
        Closed += (_, _) =>
        {
            Theme.Changed -= ApplyColors;
            UiScale.Changed -= ScaleChanged;
            _running.History.Changed -= HistoryChanged;
            _running.Settings.Changed -= SettingsChanged;
            _running.Sync.Changed -= SharingChanged;
        };
    }

    // The frame

    private void ApplyColors()
    {
        _isDark = Theme.IsDark;
        Theme.ApplyTo(Application.Current.Resources);
        OuterBorder.SetResourceReference(Border.BackgroundProperty, "ThemeWindowBackgroundBrush");
        SetResourceReference(ForegroundProperty, "ThemeTextPrimaryBrush");
        Icon = AppLogo.Icon;
        SidebarLogo.Source = AppLogo.Picture;
        ApplyFrame();
        MenuChanged();
        UiScale.ApplyToWindow(this, OuterBorder, scaleWindowBounds: true);
        if (_narrow is { } narrow)
            PutSidebarOnGlass(narrow); // it goes by the scale
    }

    private void ScaleChanged(double _) => ApplyColors();

    private void ApplyFrame()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero)
            return;
        Dwm.TrySetWindowCornerPreference(handle, Dwm.DWMWCP_ROUND);
        Dwm.TrySetImmersiveDarkMode(handle, Theme.IsDark);
        OddSnapWindowChrome.SetTitleBarHeight(this, OddSnapWindowChrome.TitleBarHeight * UiScale.Current);
    }

    private void FitOnScreen()
    {
        var area = WindowPlacement.WorkAreaOf(this);
        const double margin = 12;
        double widest = Math.Max(360, area.Width - margin * 2), highest = Math.Max(360, area.Height - margin * 2);
        (MinWidth, MinHeight) = (Math.Min(MinWidth, widest), Math.Min(MinHeight, highest));
        (Width, Height) = (Math.Min(Width, widest), Math.Min(Height, highest));
        WindowPlacement.Put(this,
            Math.Clamp(Left, area.Left + margin, Math.Max(area.Left + margin, area.Right - Width - margin)),
            Math.Clamp(Top, area.Top + margin, Math.Max(area.Top + margin, area.Bottom - Height - margin)));
    }

    private void UpdateLayoutForWidth()
    {
        bool narrow = ActualWidth < NarrowBelowWidth * UiScale.Current && Look.SystemMenuWidth == 0;
        if (_narrow != narrow)
            ApplySidebarMode(narrow);
        FitPagesToWidth();
    }

    private void FitPagesToWidth()
    {
        if (PageHost.ActualWidth <= 0)
            return; // laid out later, and this runs again then
        foreach (var page in _pages.Values)
            ((FrameworkElement)page.Content).Margin = new Thickness(0, 0, Math.Max(0, PageHost.ActualWidth - page.Padding.Left - page.Padding.Right - MaxPageWidth), PageBottomSpace);
    }

    /// <summary>On a Mac the menu is a panel of glass that reaches to the top of the window.</summary>
    partial void PutSidebarOnGlass(bool narrow);

    /// <summary>The page, a word or the colors of the menu are others now. For a system that shows the menu by itself.</summary>
    partial void MenuChanged();

    partial void HideWhatIsNotHere();

    private void ApplySidebarMode(bool narrow)
    {
        _narrow = narrow;
        // In a narrow window it takes no room of its own.
        Grid.SetColumnSpan(SidebarPane, narrow ? 2 : 1);
        if (narrow)
            SidebarPane.SetResourceReference(Border.BackgroundProperty, "SolidBackgroundFillColorQuarternaryBrush");
        else
            SidebarPane.Background = null;
        PutSidebarOnGlass(narrow);
        MenuButton.Visibility = SearchButton.Visibility = narrow ? Visibility.Visible : Visibility.Collapsed;
        SetMenuOpen(false);
    }

    /// <summary>Only matters in a narrow window; in a wide one the menu is always there.</summary>
    private void SetMenuOpen(bool open)
    {
        bool slide = open && !_menuOpen && !Motion.Disabled;
        _menuOpen = open;
        // The menu of the system is above the room of ours.
        SidebarPane.Visibility = Look.SystemMenuWidth > 0 ? Visibility.Hidden : open || _narrow == false ? Visibility.Visible : Visibility.Collapsed;
        MenuDismissArea.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        SidebarOffset.BeginAnimation(TranslateTransform.XProperty, slide ? Motion.FromTo(-SidebarPane.Width, 0, 200, Motion.SmoothOut) : null);
    }

    private void MenuButton_Click(object sender, RoutedEventArgs e)
    {
        SetMenuOpen(!_menuOpen);
        if (_menuOpen)
            _current.Focus();
    }

    private void SearchButton_Click(object sender, RoutedEventArgs e)
    {
        SetMenuOpen(true);
        UpdateLayout(); // it can't have the keyboard before it is there
        SettingsSearchBox.Focus();
    }

    private void MenuDismissArea_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => SetMenuOpen(false);

    // Pages

    private void TabChanged(object sender, RoutedEventArgs e)
    {
        if (_isReady && sender is RadioButton tab)
            ShowPage(tab, animate: true);
    }

    internal void OpenPage(string name)
    {
        var tab = name switch { "history" => HistoryTab, "privacy" => PrivacyTab, "snippets" => SnippetsTab, "about" => AboutTab, _ => GeneralTab };
        if (tab.IsChecked == true)
            ShowPage(tab, animate: false);
        else
            tab.IsChecked = true;
    }

    /// <summary>Puts this section of the open page at the top.</summary>
    internal void ScrollForPicture(string section)
    {
        var page = _pages.Values.First(one => one.Visibility == Visibility.Visible);
        page.UpdateLayout();
        var label = ((StackPanel)page.Content).Children.OfType<TextBlock>().First(one => one.Text == Parts.T(section));
        page.ScrollToVerticalOffset(label.TranslatePoint(default, (UIElement)page.Content).Y - 8);
    }

    private ScrollViewer PageOf(RadioButton tab)
    {
        if (_pages.TryGetValue(tab, out var page))
            return page;
        var content = new StackPanel();
        page = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(24, 48, 24, 0), Content = content, Visibility = Visibility.Collapsed };
        _pages[tab] = page;
        Fill(tab, content);
        PageHost.Children.Add(page);
        FitPagesToWidth();
        return page;
    }

    private void Fill(RadioButton tab, StackPanel page)
    {
        page.Children.Clear();
        _building = tab;
        _found.RemoveAll(one => one.Tab == tab);
        _shows.RemoveAll(one => one.Tab == tab);
        if (tab == GeneralTab)
            FillGeneral(page);
        else if (tab == HistoryTab)
            FillHistory(page);
        else if (tab == PrivacyTab)
            FillPrivacy(page);
        else if (tab == SnippetsTab)
            FillSnippets(page);
        else
            FillAbout(page);
    }

    /// <summary>Makes a page again after something on it is no longer true. The place it was scrolled to stays.</summary>
    private void Again(RadioButton tab)
    {
        if (!_pages.TryGetValue(tab, out var page))
            return;
        Fill(tab, (StackPanel)page.Content);
    }

    private void ShowPage(RadioButton tab, bool animate)
    {
        bool forward = NavItems.Children.IndexOf(tab) >= NavItems.Children.IndexOf(_current);
        _current = tab;
        var page = PageOf(tab);
        foreach (var (_, other) in _pages)
            other.Visibility = other == page ? Visibility.Visible : Visibility.Collapsed;
        PageTitleText.Text = tab.Content as string ?? "";
        SetMenuOpen(false);
        MenuChanged();
        if (animate)
            PageTransition.EnterPage(page, forward);
    }

    // Search

    private sealed record Found(RadioButton Tab, string Title, string About, FrameworkElement Card, string Also);
    private readonly List<Found> _found = [];

    /// <summary>Shows what a switch or a list is set to now.</summary>
    private readonly List<(RadioButton Tab, Action Show)> _shows = [];
    private RadioButton? _building;

    private void SettingsSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_isReady)
            return;
        string words = TextRules.Fold(SettingsSearchBox.Text.Trim());
        SettingsSearchResults.Items.Clear();
        if (words.Length > 0)
        {
            foreach (var tab in NavItems.Children.OfType<RadioButton>())
                PageOf(tab);
            // Every word has to be somewhere: in its name first, then in the rest of what is said about it.
            var each = words.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            bool forgives = false;
            bool Has(string text) => TextRules.Fold(text) is var folded && each.All(word => folded.Contains(word, StringComparison.Ordinal) || forgives && word.Length > 4 && TextRules.Places(folded, word).Count > 0);
            Found[] Fitting() => [.. _found.Where(one => Has(one.Title)).Concat(_found.Where(one => Has($"{one.Title} {one.Also} {one.Tab.Content}"))).Concat(_found.Where(one => Has($"{one.Title} {one.About} {one.Also}"))).Distinct().Take(8)];
            var fitting = Fitting();
            if (fitting.Length == 0)
            {
                // With a typing mistake.
                forgives = true;
                fitting = Fitting();
            }

            foreach (var one in fitting)
            {
                var title = Parts.Line(one.Title);
                var where = Parts.Line(one.Tab.Content as string ?? "", Sizes.SmallText, "TextFillColorSecondaryBrush");
                var item = new ListBoxItem { Content = new StackPanel { Children = { title, where } }, Tag = one };
                AutomationProperties.SetName(item, $"{one.Title}, {where.Text}");
                SettingsSearchResults.Items.Add(item);
            }
        }

        SettingsSearchResults.SelectedIndex = SettingsSearchResults.Items.Count > 0 ? 0 : -1;
        if (words.Length > 0 && SettingsSearchResults.Items.Count == 0)
            SettingsSearchResults.Items.Add(new ListBoxItem { Content = Parts.Line(Parts.T(words.Contains("dark", StringComparison.Ordinal) || words.Contains("theme", StringComparison.Ordinal) ? "Light or dark is the same as in your system." : "No matching settings"), color: "TextFillColorSecondaryBrush"), IsEnabled = false });
        SettingsSearchPopup.IsOpen = SettingsSearchResults.Items.Count > 0;
        MenuChanged();
    }

    private void SettingsSearchBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && SettingsSearchBox.Text.Length > 0)
            SettingsSearchBox.Text = "";
        else if (SettingsSearchResults.Items.Count == 0)
            return;
        else if (e.Key is Key.Down or Key.Up)
            SettingsSearchResults.SelectedIndex = Math.Clamp(SettingsSearchResults.SelectedIndex + (e.Key == Key.Down ? 1 : -1), 0, SettingsSearchResults.Items.Count - 1);
        else if (e.Key == Key.Enter)
            OpenFound();
        else
            return;
        e.Handled = true;
    }

    private void SettingsSearchResults_MouseUp(object sender, MouseButtonEventArgs e) => Dispatcher.BeginInvoke(OpenFound);

    private void SettingsSearchResults_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
            return;
        e.Handled = true;
        OpenFound();
    }

    private void OpenFound()
    {
        if ((SettingsSearchResults.SelectedItem as ListBoxItem)?.Tag is not Found found)
            return;
        SettingsSearchPopup.IsOpen = false;
        SettingsSearchBox.Text = "";
        found.Tab.IsChecked = true;
        UpdateLayout();
        found.Card.BringIntoView();
    }

    // Cards

    private static T Styled<T>(T element, string style) where T : FrameworkElement
    {
        element.SetResourceReference(StyleProperty, style);
        return element;
    }

    private string _section = "";

    private TextBlock Section(string text, bool first = false)
    {
        _section = Parts.T(text);
        var label = Styled(new TextBlock { Text = Parts.T(text) }, "SectionLabel");
        if (!first)
            label.Margin = new Thickness(0, 20, 0, 8);
        AutomationProperties.SetHeadingLevel(label, AutomationHeadingLevel.Level2);
        return label;
    }

    /// <summary>What people call a setting when they look for it, by its title.</summary>
    private static readonly Dictionary<string, string> OtherWords = new()
    {
        ["Start when you sign in"] = "startup boot autostart login",
        ["Use in the terminal"] = "command line console",
        ["Size"] = "font text scale zoom larger bigger",
        ["Number of copies"] = "limit maximum how many entries items",
        ["Age"] = "limit expire expiry how long days keep retention",
        ["Space on the disk"] = "limit maximum storage",
        ["Largest copy"] = "limit maximum size",
        ["Several copies together"] = "separator join line break merge",
        ["Disable animations"] = "motion",
        ["Preview"] = "large side panel show",
        ["Pinned copies on top"] = "favorites",
        ["Where it opens"] = "position window place cursor",
        ["Open clipboard"] = "shortcut hotkey keyboard keys win+v windows",
        ["Paste as plain text"] = "shortcut hotkey keyboard keys formatting",
        ["Paste the copy before the last"] = "shortcut hotkey keyboard keys previous",
        ["Paste with 1 to 9"] = "numbers digits keyboard keys",
        ["Clean links when you copy them"] = "tracking privacy url",
        ["Back up settings"] = "backup export import",
        ["Save the history in a file"] = "backup export",
        ["Add copies from a file"] = "import restore ditto maccy",
        ["Delete the history"] = "clear erase remove",
        ["Share your copies"] = "sync synchronize cloud other computers",
        ["Shared through a folder"] = "sync synchronize cloud other computers",
        ["Find words in pictures"] = "ocr screenshot image text",
        ["New rule"] = "filter ignore replace",
        ["Look for passwords and card numbers"] = "secret sensitive credit keys",
        ["Leave out an app"] = "exclude ignore block blacklist",
        ["Pause"] = "stop private incognito"
    };

    /// <summary>One setting: an icon, its name, what it means, and what changes it.</summary>
    private Border Card(string glyph, string title, string about, params UIElement[] controls)
    {
        var name = Styled(new TextBlock { Text = Parts.T(title) }, "SettingTitle");
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0), Children = { name } };
        if (about.Length > 0)
            words.Children.Add(Styled(new TextBlock { Text = Parts.T(about) }, "SettingDescription"));
        var row = Styled(new Grid(), "SettingRow");
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(Styled(new Border { Child = Styled(new TextBlock { Text = glyph }, "SettingIconGlyph") }, "SettingIconFrame"));
        Grid.SetColumn(words, 1);
        row.Children.Add(words);
        if (controls.Length > 0)
        {
            var side = WindowParts.Row(8, controls);
            side.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(side, 2);
            row.Children.Add(side);
        }

        foreach (var control in controls)
            if (AutomationProperties.GetName(control).Length == 0 && control is not Wpf.Ui.Controls.Button)
                AutomationProperties.SetName(control, name.Text);
        var card = Styled(new Border { Child = row }, "SettingCard");
        _found.Add(new Found(_building!, name.Text, about.Length > 0 ? Parts.T(about) : "", card, _section + " " + (OtherWords.TryGetValue(title, out var others) ? Parts.T(others) : "")));
        return card;
    }

    /// <summary>A row that opens something is one big button with an arrow at its end.</summary>
    private Wpf.Ui.Controls.CardAction Link(string glyph, string title, string about, Action open)
    {
        var card = Card(glyph, title, about);
        var row = card.Child;
        card.Child = null;
        var link = Styled(new Wpf.Ui.Controls.CardAction { Content = row }, "LinkCard");
        AutomationProperties.SetName(link, Parts.T(title));
        AutomationProperties.SetHelpText(link, Parts.T(about));
        link.Click += (_, _) => open();
        _found[^1] = _found[^1] with { Card = link };
        return link;
    }

    private Wpf.Ui.Controls.ToggleSwitch Switch(Func<Settings, bool> get, Action<Settings, bool> set, Action? changed = null)
    {
        var toggle = new Wpf.Ui.Controls.ToggleSwitch { IsChecked = get(_running.Settings.Current), OffContent = Parts.T("Off"), OnContent = Parts.T("On"), LabelPosition = "Left".ToLabelPosition() };
        void Changed()
        {
            if (get(_running.Settings.Current) == (toggle.IsChecked == true))
                return; // it was changed elsewhere, and is only shown here
            _running.Settings.Change(all => set(all, toggle.IsChecked == true));
            changed?.Invoke();
        }

        toggle.Checked += (_, _) => Changed();
        toggle.Unchecked += (_, _) => Changed();
        _shows.Add((_building!, () =>
        {
            if (get(_running.Settings.Current) is var now && now != toggle.IsChecked)
                toggle.IsChecked = now;
        }));
        return toggle;
    }

    private ComboBox Choice<T>(Func<Settings, T> get, Action<Settings, T> set, params (T Value, string Text)[] options) => Choice(get, set, null, options);

    /// <param name="allows">Asks the user first, when it needs that. It gets the change.</param>
    private ComboBox Choice<T>(Func<Settings, T> get, Action<Settings, T> set, Func<Action<Settings>, bool>? allows, params (T Value, string Text)[] options)
    {
        var box = new ComboBox { MinWidth = 160 };
        var now = get(_running.Settings.Current);
        int at = Array.FindIndex(options, option => EqualityComparer<T>.Default.Equals(option.Value, now));
        // A value from a file that was changed by hand.
        if (at < 0)
            (options, at) = ([.. options, (now, now?.ToString() ?? "")], options.Length);
        foreach (var (_, text) in options)
            box.Items.Add(new ComboBoxItem { Content = Parts.T(text) });
        box.SelectedIndex = at;
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedIndex is not (>= 0 and var chosen) || chosen >= options.Length || EqualityComparer<T>.Default.Equals(options[chosen].Value, get(_running.Settings.Current)))
                return;
            if (allows is null)
                _running.Settings.Change(all => set(all, options[chosen].Value));
            else
                // The list has to close first.
                Dispatcher.BeginInvoke(() =>
                {
                    if (box.SelectedIndex == chosen && allows(all => set(all, options[chosen].Value)))
                        _running.Settings.Change(all => set(all, options[chosen].Value));
                    else
                        ShowNow();
                });
        };
        // It can be changed in the terminal, or by adding a file.
        void ShowNow()
        {
            var value = get(_running.Settings.Current);
            if (Array.FindIndex(options, option => EqualityComparer<T>.Default.Equals(option.Value, value)) is >= 0 and var index && index != box.SelectedIndex)
                box.SelectedIndex = index;
        }

        _shows.Add((_building!, ShowNow));
        return box;
    }

    private static Wpf.Ui.Controls.Button Push(string text, Action clicked, bool does = false)
    {
        var button = WindowParts.Answer(text, clicked, does);
        button.VerticalAlignment = VerticalAlignment.Center;
        return button;
    }
}
