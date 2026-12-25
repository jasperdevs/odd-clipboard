using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using OddClipboard.Services;
using OddSnap.Helpers;
using OddSnap.Services;
using OddSnap.UI;
using Button = Wpf.Ui.Controls.Button;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Image = System.Windows.Controls.Image;
using Orientation = System.Windows.Controls.Orientation;

namespace OddClipboard.UI;

/// <summary>The first start, in the layout of OddSnap's setup: the shortcut, what is kept, and done.</summary>
internal sealed class SetupWindow : Window
{
    private readonly Running _running;
    private readonly StackPanel[] _pages;
    private readonly Border[] _dots;
    private readonly Grid _host = new();
    private readonly Button _skip, _back, _next;
    private int _page;

    public SetupWindow(Running running)
    {
        _running = running;
        Title = "OddClipboard";
        Width = 520;
        Height = 672;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;
        SetResourceReference(FontFamilyProperty, "UiFontFamily");
        SetResourceReference(ForegroundProperty, "TextFillColorPrimaryBrush");
        Icon = AppLogo.Icon;

        _pages = [ShortcutPage(), HowPage(), KeepingPage(), DonePage()];
        _dots = [.. _pages.Select(_ => new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 8, 0) })];
        foreach (var dot in _dots)
            dot.SetResourceReference(Border.BackgroundProperty, "TextFillColorPrimaryBrush");
        foreach (var page in _pages)
            _host.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = page, Padding = new Thickness(0, 0, 20, 0) });
        _host.Margin = new Thickness(32, 28, 12, 0);

        _skip = WindowParts.Answer("Skip setup", Close);
        _back = WindowParts.Answer("Back", () => Show(_page - 1));
        _next = WindowParts.Answer("Next", () =>
        {
            if (_page == _pages.Length - 1)
                Close();
            else
                Show(_page + 1);
        }, does: true);
        var dots = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var dot in _dots)
            dots.Children.Add(dot);
        var answers = WindowParts.Row(8, _skip, _back, _next);
        Grid.SetColumn(answers, 1);
        var footer = new Grid { Margin = new Thickness(32, 16, 32, 24), Children = { dots, answers } };
        footer.ColumnDefinitions.Add(new ColumnDefinition());
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetRow(footer, 1);

        var close = Parts.IconButton("\uE8BB", "Skip setup", Close, Sizes.TitleBarIcon);
        close.Width = 46;
        close.Visibility = OperatingSystem.IsWindows() ? Visibility.Visible : Visibility.Collapsed; // elsewhere the system draws one
        close.HorizontalAlignment = HorizontalAlignment.Right;
        close.VerticalAlignment = VerticalAlignment.Top;
        System.Windows.Controls.Panel.SetZIndex(close, 10);
        var layout = new Grid { Children = { _host, footer, close } };
        layout.RowDefinitions.Add(new RowDefinition());
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var content = new Border { Child = layout, BorderThickness = Look.Outline };
        content.SetResourceReference(Border.BackgroundProperty, "SolidBackgroundFillColorBaseBrush");
        content.SetResourceReference(Border.BorderBrushProperty, "SurfaceStrokeColorFlyoutBrush");
        Content = content;
        OddSnapWindowChrome.Apply(this);
        Parts.Read(this);
        UiScale.ApplyToWindow(this, content, scaleWindowBounds: true);
        MouseLeftButtonDown += (_, e) =>
        {
            if (e.GetPosition(this).Y < 48)
                DragMove();
        };
        Closed += (_, _) => _running.Settings.Change(all => all.IsSetUp = true);
        Show(0);
    }

    internal void Show(int page)
    {
        bool forward = page >= _page;
        _page = Math.Clamp(page, 0, _pages.Length - 1);
        for (int i = 0; i < _pages.Length; i++)
        {
            ((UIElement)_pages[i].Parent!).Visibility = i == _page ? Visibility.Visible : Visibility.Collapsed;
            _dots[i].Opacity = i == _page ? 1 : 0.35;
        }

        bool last = _page == _pages.Length - 1;
        _skip.Visibility = last ? Visibility.Collapsed : Visibility.Visible;
        _back.Visibility = _page > 0 ? Visibility.Visible : Visibility.Collapsed;
        _next.Content = Parts.T(last ? "Get started" : "Next");
        if (IsLoaded)
            PageTransition.EnterTab(_pages[_page], forward);
    }

    // Pages

    private static StackPanel Page(string title, string subtitle)
    {
        var heading = Parts.Line(Parts.T(title), Sizes.Title, wraps: true);
        heading.FontWeight = FontWeights.SemiBold;
        heading.SetResourceReference(TextBlock.FontFamilyProperty, "UiDisplayFontFamily");
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level1);
        var line = Parts.Line(Parts.T(subtitle), color: "TextFillColorSecondaryBrush", wraps: true);
        line.Margin = new Thickness(0, 4, 0, 20);
        return new StackPanel { Children = { heading, line } };
    }

    private static Border Row(string title, string about, UIElement control)
    {
        var name = Parts.Line(Parts.T(title), wraps: true);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0), Children = { name } };
        if (about.Length > 0)
        {
            var line = Parts.Line(Parts.T(about), Sizes.SmallText, "TextFillColorSecondaryBrush", wraps: true);
            line.Margin = new Thickness(0, 2, 0, 0);
            words.Children.Add(line);
        }

        var row = new Grid { Children = { words } };
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (control is FrameworkElement element)
            element.VerticalAlignment = VerticalAlignment.Center;
        if (AutomationProperties.GetName(control).Length == 0)
            AutomationProperties.SetName(control, name.Text);
        Grid.SetColumn(control, 1);
        row.Children.Add(control);
        var card = new Border { Child = row, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(16, 8, 16, 8), MinHeight = 56, Margin = new Thickness(0, 0, 0, 4) };
        card.SetResourceReference(Border.BackgroundProperty, "CardBackgroundFillColorDefaultBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "CardStrokeColorDefaultBrush");
        return card;
    }

    private StackPanel ShortcutPage()
    {
        var page = Page("Welcome to OddClipboard", "Everything you copy stays available. Choose the shortcut that opens it.");
        page.Children.Insert(0, new Image { Source = AppLogo.Picture, Width = 48, Height = 48, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 12) });
        var said = Parts.Line("", Sizes.SmallText, "SystemFillColorCautionBrush", wraps: true);
        said.Margin = new Thickness(0, 8, 0, 0);
        AutomationProperties.SetLiveSetting(said, AutomationLiveSetting.Polite);
        page.Children.Add(Row("Open clipboard", OperatingSystem.IsWindows() ? "Win+V opens OddClipboard instead of the clipboard of Windows while it runs. Click the box to choose other keys." : "Click the box to choose other keys.",
            ShortcutBox.Create("Open clipboard", () => (_running.Settings.Current.OpenModifiers, _running.Settings.Current.OpenKey), (modifiers, key) =>
            {
                _running.Settings.Change(all => (all.OpenModifiers, all.OpenKey) = (modifiers, key));
                said.Text = _running.TakeShortcuts().Contains(Shortcuts.Show) ? Parts.T("Another app has {0}. Choose another one.", HotkeyFormatter.Format(modifiers, key)) : "";
            }, text => said.Text = text)));
        page.Children.Add(Row("Start when you sign in", "Only what you copy while OddClipboard runs is kept.", Toggle(all => all.StartWithSystem, (all, on) => all.StartWithSystem = on, () => StartEntry.TrySet(_running.Settings.Current.StartWithSystem))));
        if (!_running.Paster.CanPaste)
        {
            var allow = WindowParts.Answer("Allow", _running.Paster.AskForPermission);
            page.Children.Add(Row("Allow OddClipboard to paste", OperatingSystem.IsMacOS()
                ? "macOS wants you to turn it on under Privacy & Security, Accessibility. Without it OddClipboard only copies, and you press ⌘V."
                : "Your desktop asks once. Without it OddClipboard only copies, and you press Ctrl+V.", allow));
            // Shown as done as soon as it is, while this window is open.
            var look = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            look.Tick += (_, _) =>
            {
                if (!_running.Paster.CanPaste)
                    return;
                look.Stop();
                allow.Content = Parts.T("Allowed");
                allow.IsEnabled = false;
            };
            Loaded += (_, _) => look.Start();
            Closed += (_, _) => look.Stop();
        }

        if (_running.Keeper.Clipboard.Problem is { } problem)
            said.Text = Parts.T(problem);
        page.Children.Add(said);
        return page;
    }

    private StackPanel KeepingPage()
    {
        var page = Page("What it keeps", "Your copies are encrypted and never leave this computer. What password managers copy is never kept.");
        page.Children.Add(Row("Pictures", "Screenshots and pictures from websites and apps.", Toggle(all => all.KeepPictures, (all, on) => all.KeepPictures = on)));
        page.Children.Add(Row("Files", "Only where they are, not what's in them.", Toggle(all => all.KeepFiles, (all, on) => all.KeepFiles = on)));
        page.Children.Add(Row("Hide keys and card numbers", "They are never saved to the disk, and gone after 10 minutes.", Toggle(all => all.FindSecrets, (all, on) => all.FindSecrets = on)));
        page.Children.Add(Row("Look for updates", "Asks GitHub once a day which version is the newest.", Toggle(all => all.LookForUpdates, (all, on) => all.LookForUpdates = on)));
        var more = Parts.Line(Parts.T("It keeps 1,000 copies for 3 months. You can change that and leave out apps in the settings."), Sizes.SmallText, "TextFillColorSecondaryBrush", wraps: true);
        more.Margin = new Thickness(0, 8, 0, 0);
        page.Children.Add(more);
        return page;
    }

    private StackPanel DonePage()
    {
        var page = Page("You're all set!", OperatingSystem.IsMacOS() ? "OddClipboard is in the menu bar at the top. Copy something and try the shortcut." : "OddClipboard is next to the clock. Copy something and try the shortcut.");
        var shortcut = new StackPanel();
        page.Children.Add(shortcut);
        void ShowShortcut()
        {
            shortcut.Children.Clear();
            if (_running.Settings.Current is { OpenKey: not 0 } chosen)
                AddKey(shortcut, HotkeyFormatter.Format(chosen.OpenModifiers, chosen.OpenKey), "Shows what you copied");
        }

        ShowShortcut();
        page.IsVisibleChanged += (_, _) => ShowShortcut();
        AddKey(page, Parts.T(OperatingSystem.IsMacOS() ? "Click" : "Right-click"), "The icon has pause, snippets, and settings");
        if (TerminalCommand.FileToChange is { } file)
        {
            System.Windows.Controls.Button add = null!;
            add = WindowParts.Answer("Add", () =>
            {
                bool done = TerminalCommand.TrySet(true, mayChangeFile: true) is null;
                add.Content = Parts.T(done ? "Added" : "That didn't work");
                add.IsEnabled = false;
            });
            page.Children.Add(Row("Use in the terminal", Parts.T("Type oddclipboard in any new terminal. This adds a line to {0}.", "~/" + System.IO.Path.GetRelativePath(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), file)), add));
        }

        return page;
    }

    private static StackPanel HowPage()
    {
        var page = Page("How it works", "Copy as always. Then press the shortcut, type a few letters or press an arrow key, and press Enter.");
        page.Children.Insert(2, new PickPicture());
        AddKey(page, HotkeyFormatter.Shown("Enter"), "Pastes the copy you chose");
        AddKey(page, HotkeyFormatter.Shown("Shift+Enter"), "Pastes it without fonts and colors");
        AddKey(page, HotkeyFormatter.Shown("Ctrl+1") + " – 9", "Pastes one of the newest");
        AddKey(page, HotkeyFormatter.Shown("Ctrl+P"), "Pins it, so that it stays");
        return page;
    }

    private static void AddKey(StackPanel page, string keys, string does)
    {
        var name = Parts.Line(keys, Sizes.SmallText);
        name.TextAlignment = TextAlignment.Center;
        name.FlowDirection = System.Windows.FlowDirection.LeftToRight;
        var cap = new Border { Child = name, CornerRadius = new CornerRadius(4), Padding = new Thickness(8, 4, 8, 4), MinWidth = 96, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
        cap.SetResourceReference(Border.BackgroundProperty, "SubtleFillColorSecondaryBrush");
        var what = Parts.Line(Parts.T(does), wraps: true);
        what.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(what, 1);
        var row = new Grid { Margin = new Thickness(0, 0, 0, 12), Children = { cap, what } };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        page.Children.Add(row);
    }

    private Wpf.Ui.Controls.ToggleSwitch Toggle(Func<Settings, bool> get, Action<Settings, bool> set, Action? changed = null)
    {
        var toggle = new Wpf.Ui.Controls.ToggleSwitch { IsChecked = get(_running.Settings.Current), OffContent = Parts.T("Off"), OnContent = Parts.T("On"), LabelPosition = "Left".ToLabelPosition() };
        void Changed()
        {
            _running.Settings.Change(all => set(all, toggle.IsChecked == true));
            changed?.Invoke();
        }

        toggle.Checked += (_, _) => Changed();
        toggle.Unchecked += (_, _) => Changed();
        return toggle;
    }
}
