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

/// <summary>The first start: one question, and then the shortcut is tried for real. It is the same window in every app of the family.</summary>
internal sealed class SetupWindow : Window
{
    private readonly Running _running;
    private readonly StackPanel[] _pages;
    private readonly Border[] _dots;
    private readonly Grid _host = new();
    private readonly Button _back, _next;
    private readonly Wpf.Ui.Controls.TextBox _try = new() { AcceptsReturn = true, TextAlignment = TextAlignment.Left, TextWrapping = TextWrapping.Wrap, Height = 72, FontSize = Sizes.Text, Padding = new Thickness(12, 8, 12, 8), VerticalContentAlignment = VerticalAlignment.Top, ClearButtonEnabled = false };
    private int _page;
    private bool _isDone;
    private long _example;

    public SetupWindow(Running running)
    {
        _running = running;
        Title = "OddClipboard";
        Width = 520;
        Height = 560;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        SetResourceReference(FontFamilyProperty, "UiFontFamily");
        SetResourceReference(ForegroundProperty, "TextFillColorPrimaryBrush");
        Icon = AppLogo.Icon;

        _pages = [WelcomePage(), TryPage()];
        _dots = [.. _pages.Select(_ => new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 8, 0) })];
        foreach (var dot in _dots)
            dot.SetResourceReference(Border.BackgroundProperty, "TextFillColorPrimaryBrush");
        foreach (var page in _pages)
            _host.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = page, Padding = new Thickness(32, 28, 32, 0) });

        _back = WindowParts.Answer("Back", () => Show(_page - 1));
        _next = WindowParts.Answer("Next", () =>
        {
            if (_page < _pages.Length - 1)
            {
                Show(_page + 1);
                return;
            }

            _isDone = true;
            Close();
        }, does: true);
        var dots = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var dot in _dots)
            dots.Children.Add(dot);
        // These go forward, so the main one is the last on every system.
        _back.Margin = new Thickness(0, 0, 8, 0);
        var answers = new StackPanel { Orientation = Orientation.Horizontal, Children = { _back, _next } };
        Grid.SetColumn(answers, 1);
        var footer = new Grid { Margin = new Thickness(32, 16, 32, 24), Children = { dots, answers } };
        footer.ColumnDefinitions.Add(new ColumnDefinition());
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetRow(footer, 1);

        var close = Parts.IconButton("\uE8BB", "Close", Close, Sizes.TitleBarIcon);
        close.Width = 46;
        close.Focusable = false;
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
        Closed += (_, _) => Finish();
        Show(0);
    }

    /// <summary>Whoever closes it with its cross said nothing about the system, so nothing is changed there.</summary>
    private void Finish()
    {
        _running.Settings.Change(all =>
        {
            all.IsSetUp = true;
            if (!_isDone)
                all.StartWithSystem = false;
        });
        if (_isDone)
            StartEntry.TrySet(_running.Settings.Current.StartWithSystem);
        if (_example != 0)
            _running.History.Delete(_example);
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
        _back.Visibility = _page > 0 ? Visibility.Visible : Visibility.Collapsed;
        _next.Content = Parts.T(last ? "Start" : "Next");
        if (last)
        {
            // Somebody who has copied nothing yet needs something to paste.
            if (_example == 0 && !_running.History.Copies.Any())
                _example = _running.History.Add(ClipContent.FromText(Parts.T("Hello! This came out of your history.")), "OddClipboard")?.Id ?? 0;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () => _try.Focus());
        }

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

    private StackPanel WelcomePage()
    {
        var page = Page("Welcome to OddClipboard", "Everything you copy stays here. One shortcut brings it back.");
        page.Children.Insert(0, new Image { Source = AppLogo.OnTile, Width = 56, Height = 56, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 12) });
        page.Children.Add(Row("Start when you sign in", "Only what you copy while OddClipboard runs is kept.", Toggle(all => all.StartWithSystem, (all, on) => all.StartWithSystem = on)));
        return page;
    }

    private StackPanel TryPage()
    {
        var page = Page("Try it", "Press the shortcut, then Enter. The words land in the box below.");
        var said = Parts.Line("", Sizes.SmallText, "SystemFillColorCautionBrush", wraps: true);
        said.Margin = new Thickness(0, 8, 0, 0);
        AutomationProperties.SetLiveSetting(said, AutomationLiveSetting.Polite);
        page.Children.Add(Row("Shortcut", "Click the box to press other keys.",
            ShortcutBox.Create("Shortcut", () => (_running.Settings.Current.OpenModifiers, _running.Settings.Current.OpenKey), (modifiers, key) =>
            {
                _running.Settings.Change(all => (all.OpenModifiers, all.OpenKey) = (modifiers, key));
                said.Text = _running.TakeShortcuts().Contains(Shortcuts.Show) ? Parts.T("Another app has {0}. Choose another one.", HotkeyFormatter.Format(modifiers, key)) : "";
                Dispatcher.BeginInvoke(DispatcherPriority.Input, () => _try.Focus());
            }, (modifiers, key) => ShortcutBox.ProblemOf(_running.Settings.Current, nameof(Settings.OpenKey), modifiers, key), text => said.Text = text)));
        if (!_running.Paster.CanPaste)
        {
            var allow = WindowParts.Answer("Allow", _running.Paster.AskForPermission);
            page.Children.Add(Row("Let OddClipboard paste", OperatingSystem.IsMacOS()
                ? "macOS asks for it under Privacy & Security, Accessibility. Without it you press ⌘V yourself."
                : "Your desktop asks once. Without it you press Ctrl+V yourself.", allow));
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

        _try.PlaceholderText = Parts.T("Paste here");
        _try.Margin = new Thickness(0, 8, 0, 0);
        AutomationProperties.SetName(_try, Parts.T("Paste here"));
        page.Children.Add(_try);
        if (_running.Keeper.Clipboard.Problem is { } problem)
            said.Text = Parts.T(problem);
        page.Children.Add(said);
        var where = Parts.Line(Parts.T(OperatingSystem.IsMacOS() ? "OddClipboard waits in the menu bar at the top." : "OddClipboard waits next to the clock."), Sizes.SmallText, "TextFillColorSecondaryBrush", wraps: true);
        where.Margin = new Thickness(0, 12, 0, 0);
        page.Children.Add(where);
        return page;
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
