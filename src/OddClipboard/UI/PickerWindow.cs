using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using OddClipboard.Platform;
using OddClipboard.Services;
using OddSnap.Helpers;
using OddSnap.Services;
using OddSnap.UI;
using Brushes = System.Windows.Media.Brushes;
using Button = Wpf.Ui.Controls.Button;
using Control = System.Windows.Controls.Control;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using ListBox = System.Windows.Controls.ListBox;
using MenuItem = System.Windows.Controls.MenuItem;
using Panel = System.Windows.Controls.Panel;
using Orientation = System.Windows.Controls.Orientation;
using Rectangle = System.Drawing.Rectangle;
using SelectionMode = System.Windows.Controls.SelectionMode;
using TextBlock = System.Windows.Controls.TextBlock;

namespace OddClipboard.UI;

/// <summary>What the list shows.</summary>
internal enum PickerFilter { All, Text, Links, Pictures, Files, Colors, Pinned, Snippets }

/// <summary>
/// The window of the shortcut: everything that was copied, newest first, with the keyboard in the search box all the
/// time. It is made once and only hidden after that, so that it is there at once.
/// </summary>
internal sealed partial class PickerWindow : BareWindow
{
    private const double FullWidth = 440, FullHeight = 540;

    /// <summary>With the preview it is this much wider.</summary>
    private const double PreviewShare = 0.8, PreviewWidth = FullWidth * PreviewShare;

    /// <summary>All filters have room in it.</summary>
    private const double LeastWidth = 384;

    /// <summary>Rows are made when they come into view, this many at a time. The first ones fill the window.</summary>
    private const int FirstPage = 12, NextPage = 30;

    private static readonly (PickerFilter Filter, string Glyph, string Name)[] Filters =
    [
        (PickerFilter.All, "\uE8FD", "Everything"), (PickerFilter.Text, "\uE8D2", "Text"), (PickerFilter.Links, "\uE71B", "Links"), (PickerFilter.Pictures, "\uE91B", "Pictures"),
        (PickerFilter.Files, "\uE8B7", "Files"), (PickerFilter.Colors, "\uE790", "Colors"), (PickerFilter.Pinned, "\uE718", "Pinned"), (PickerFilter.Snippets, "\uE70B", "Snippets")
    ];

    private readonly Running _running;
    private readonly Wpf.Ui.Controls.TextBox _search = new() { Height = 36, FontSize = Sizes.Text, ClearButtonEnabled = false, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(8, 4, 8, 4) };
    private readonly ListBox _list = new() { BorderThickness = new Thickness(0), Background = Brushes.Transparent, SelectionMode = SelectionMode.Single, Focusable = false, Padding = new Thickness(0) };
    private readonly Button _newSnippet = new();
    private readonly TextBlock _empty = Parts.Line("", wraps: true), _emptyMore = Parts.Line("", color: "TextFillColorSecondaryBrush", wraps: true);
    private readonly TextBlock _status = Parts.Line("", Sizes.SmallText, "TextFillColorSecondaryBrush");
    private readonly TextBlock _spoken = new() { FontSize = 1, Opacity = 0, IsHitTestVisible = false, Height = 1, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom };
    private readonly Button _pause, _more, _large, _plus;
    private readonly PreviewPane _preview;
    private readonly ColumnDefinition _previewRoom = new() { Width = new GridLength(0) };
    private readonly Dictionary<PickerFilter, FilterButton> _filters = [];
    private readonly Border _content;

    private PasteTarget _target = new(0, null, null);
    private IReadOnlyList<ClipEntry> _shown = [];
    private readonly List<long> _marked = [];
    private PickerFilter _filter;
    private string? _group, _app;
    private int _days;
    private int _onTop;
    private int _version;
    private int _holds;

    /// <summary>For pictures of it: it does not close when something else is in front.</summary>
    internal bool StaysOpen { get; init; }

    /// <summary>What was deleted here, the last at the end. Ctrl+Z brings it back one after the other, also shortly after closing.</summary>
    /// <summary>What Ctrl+Z brings back, the last at the end: what was deleted, or a text as it was before an edit.</summary>
    private readonly List<(History.Deleted? Deleted, History.Former? Former)> _deleted = [];
    private readonly DispatcherTimer _forget = new() { Interval = TimeSpan.FromMinutes(1) };
    private bool _typedSince;

    /// <summary>What the line at the bottom says until the next key.</summary>
    private string? _note;

    public PickerWindow(Running running)
    {
        _running = running;
        Title = "OddClipboard";
        Width = FullWidth;
        Height = FullHeight;
        MinWidth = LeastWidth;
        MinHeight = 300;
        ShowInTaskbar = false;
        Topmost = true;
        ResizeMode = ResizeMode.CanResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        SetResourceReference(FontFamilyProperty, "UiFontFamily");
        SetResourceReference(ForegroundProperty, "TextFillColorPrimaryBrush");

        _pause = Parts.IconButton("\uE769", "Pause", () =>
        {
            if (_running.Settings.Current.IsPausedNow)
                _running.Resume();
            else
                _running.Pause(null);
            _search.Focus();
        });
        _more = Parts.IconButton("\uE71C", "Show only", OpenFilters);
        _more.ToolTip = Parts.T("Show only") + "  " + HotkeyFormatter.Shown("Ctrl+F");
        _plus = Parts.IconButton("\uE710", "New snippet", NewSnippet);
        _plus.ToolTip = Parts.T("New snippet") + "  " + HotkeyFormatter.Shown("Ctrl+N");
        _large = Parts.IconButton("\uE8A0", "Preview", TogglePreview);
        _large.ToolTip = Parts.T("Preview") + "  " + Parts.T("Space");
        _preview = new PreviewPane(running, text => Finish(() => _running.Pasting.PasteText(text, _target)));

        var layout = new Grid();
        foreach (var height in (GridLength[])[GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto])
            layout.RowDefinitions.Add(new RowDefinition { Height = height });
        void Put(UIElement part, int row)
        {
            Grid.SetRow(part, row);
            layout.Children.Add(part);
        }

        Put(BuildSearch(), 0);
        Put(BuildFilters(), 1);
        Put(BuildList(), 2);
        Put(BuildFooter(), 3);

        var both = new Grid();
        both.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        both.ColumnDefinitions.Add(_previewRoom);
        both.Children.Add(layout);
        Grid.SetColumn(_preview, 1);
        both.Children.Add(_preview);
        _content = new Border { Child = both, BorderThickness = Look.Outline };
        _content.SetResourceReference(Border.BackgroundProperty, "SolidBackgroundFillColorBaseBrush");
        _content.SetResourceReference(Border.BorderBrushProperty, "SurfaceStrokeColorFlyoutBrush");
        Content = _content;
        Parts.Read(this);
        OddSnapWindowChrome.Apply(this);
        DressForSystem();
        // Where there is nothing to press, the whole window can be moved.
        _content.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState != MouseButtonState.Pressed || e.OriginalSource is not (Border or Grid or Panel))
                return;
            _holds++;
            try { DragMove(); }
            catch (InvalidOperationException) { } // the button is up again
            _holds--;
            _search.Focus();
        };

        _soon.Tick += (_, _) => Prepare();
        _forget.Tick += (_, _) => ForgetDeleted();
        PreviewKeyDown += KeyPressed;
        Deactivated += (_, _) =>
        {
            if (_holds == 0 && !StaysOpen && IsVisible)
                LeftBehind();
        };
        Closing += (_, e) =>
        {
            // Alt+F4 is only for now, too.
            if (Running.Current is not null && Application.Current?.Dispatcher.HasShutdownStarted == false)
            {
                e.Cancel = true;
                Dismiss();
            }
        };
        _running.History.Changed += HistoryChanged;
        _running.Settings.Changed += SettingsChanged;
        Closed += (_, _) =>
        {
            _soon.Stop();
            ForgetDeleted();
            _running.History.Changed -= HistoryChanged;
            _running.Settings.Changed -= SettingsChanged;
        };
    }

    // The parts

    private Grid BuildSearch()
    {
        var row = new Grid { Margin = new Thickness(12, 12, 12, 8) };
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _search.PlaceholderText = Parts.T("Search what you copied");
        _search.Icon = new Wpf.Ui.Controls.SymbolIcon(Wpf.Ui.Controls.SymbolRegular.Search16);
        AutomationProperties.SetName(_search, Parts.T("Search what you copied"));
        // The menu key opens the menu of the chosen copy, and the box would add its own on top.
        _search.ContextMenuOpening += (_, e) => e.Handled = _menu is not null;
        if (OperatingSystem.IsWindows())
            _search.FocusVisualStyle = null; // a black frame after a shortcut, and the blue line shows it already
        _search.TextChanged += (_, _) =>
        {
            _typedSince = _search.Text.Length > 0; // then Ctrl+Z is about the words in the box
            Refresh(selectFirst: true);
        };
        row.Children.Add(_search);
        return row;
    }

    private Grid BuildFilters()
    {
        var row = new Grid { Margin = new Thickness(12, 0, 12, 8) };
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (filter, glyph, name) in Filters)
        {
            var button = new FilterButton(glyph, Parts.T(name), () => Choose(filter));
            _filters[filter] = button;
            buttons.Children.Add(button.Root);
        }

        _filters[PickerFilter.All].IsChosen = true;
        row.Children.Add(buttons);
        _plus.Visibility = Visibility.Collapsed;
        var right = new StackPanel { Orientation = Orientation.Horizontal, Children = { _plus, _more } };
        Grid.SetColumn(right, 1);
        row.Children.Add(right);
        return row;
    }

    private Grid BuildList()
    {
        _list.SetResourceReference(Control.ForegroundProperty, "TextFillColorPrimaryBrush");
        _list.ItemContainerStyle = PickerRow.ItemStyle();
        _list.Margin = new Thickness(8, 0, 4, 0);
        ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Disabled);
        ScrollByPixels(_list);
        KeyboardNavigation.SetTabNavigation(_list, KeyboardNavigationMode.None);
        AutomationProperties.SetName(_list, Parts.T("Copies"));
        _list.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, e) =>
        {
            // Not while it is laid out for the first time: those further down would hold up the first ones.
            _scroller = e.OriginalSource as ScrollViewer ?? _scroller;
            if (e.VerticalChange > 0 && e.VerticalOffset + e.ViewportHeight * 2 >= e.ExtentHeight)
                ShowMore(NextPage);
            else if (e.VerticalChange < 0 && e.VerticalOffset < e.ViewportHeight)
                // Not at once: while this is told, nothing can be laid out, and the list would jump.
                Dispatcher.BeginInvoke(() =>
                {
                    if (_scroller?.VerticalOffset < _scroller?.ViewportHeight)
                        ShowEarlier(NextPage);
                });
        }));
        _list.SelectionChanged += (_, _) => SelectionMoved();

        _empty.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        _emptyMore.FontSize = Sizes.SmallText;
        _empty.FontWeight = FontWeights.SemiBold;
        _empty.TextAlignment = _emptyMore.TextAlignment = TextAlignment.Center;
        _emptyMore.Margin = new Thickness(0, 4, 0, 0);
        _newSnippet.Content = Parts.T("New snippet");
        _newSnippet.HorizontalAlignment = HorizontalAlignment.Center;
        _newSnippet.Margin = new Thickness(0, 16, 0, 0);
        _newSnippet.Visibility = Visibility.Collapsed;
        _newSnippet.ToolTip = HotkeyFormatter.Shown("Ctrl+N");
        _newSnippet.Click += (_, _) => NewSnippet();
        AutomationProperties.SetLiveSetting(_empty, AutomationLiveSetting.Polite);
        AutomationProperties.SetLiveSetting(_emptyMore, AutomationLiveSetting.Polite);
        var empty = new StackPanel { MaxWidth = 300, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(32, 0, 32, 32), Children = { _empty, _emptyMore, _newSnippet } };
        AutomationProperties.SetLiveSetting(_spoken, AutomationLiveSetting.Assertive);
        return new Grid { Children = { _list, empty, _spoken } };
    }

    private Grid BuildFooter()
    {
        var footer = new Grid { Margin = new Thickness(16, 6, 12, 8), Height = Sizes.ControlHeight };
        footer.ColumnDefinitions.Add(new ColumnDefinition());
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _status.VerticalAlignment = VerticalAlignment.Center;
        footer.Children.Add(_status);
        var settings = Parts.IconButton("\uE713", "Settings", () => _running.ShowSettings());
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Children = { _large, _pause, settings } };
        Grid.SetColumn(buttons, 1);
        footer.Children.Add(buttons);
        return footer;
    }

    // Opening and closing

    /// <summary>Shows it next to where the user types, with everything as at the start.</summary>
    public void Open(PasteTarget target)
    {
        _target = target;
        _soon.Stop();
        _forget.Stop();
        bool isReady = _isReady && Volatile.Read(ref _isStale) == 0;
        _isReady = false;
        if (!isReady)
            Reset();
        ApplyScale();
        Place(target);
        if (isReady)
        {
            var now = DateTime.Now;
            foreach (var row in _list.Items.OfType<PickerRow>())
                row.ShowTime(now);
        }
        else
            Refresh(selectFirst: true, atOnce: true);
        ShowPause();
        _opened++;
        Show();
        Activate();
        TakeKeyboard();
        // Forgets the keys of the shortcut.
        bool wasNotAsked = false;
        WasNotAsked(ref wasNotAsked);
        _search.Focus();
        SelectionMoved();
        // The rest of the rows, once the window is there.
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () => ShowMore(NextPage));
    }

    /// <summary>The ground and the edges, as this system has them for a window like this.</summary>
    partial void DressForSystem();

    partial void TakeKeyboard();
    partial void WasNotAsked(ref bool wasNotAsked);
    partial void IsFrontFree(ref nint other, ref bool isFree);

    /// <summary>
    /// Something else has the keyboard, so this closes: at once after a click or a change to another window. But a window can
    /// also just flash up, such as the console of a program that runs now and then. This one must not vanish for that while
    /// someone types into it, so it waits a moment and takes the keyboard back.
    /// </summary>
    private async void LeftBehind()
    {
        bool wasNotAsked = false;
        WasNotAsked(ref wasNotAsked);
        int version = _opened;
        nint other = 0;
        for (int i = 0; wasNotAsked && i < 20; i++)
        {
            await Task.Delay(100);
            if (!IsVisible || version != _opened || _holds > 0)
                return;
            bool isFree = false;
            IsFrontFree(ref other, ref isFree);
            if (!isFree)
            {
                // A click there, or a change to yet another window.
                WasNotAsked(ref wasNotAsked);
                continue;
            }

            Log.Info("window", $"Something flashed up for {(i + 1) * 100} ms, and it stays open");
            Activate();
            TakeKeyboard();
            _search.Focus();
            return;
        }

        Dismiss();
    }

    /// <summary>The list is as it is at the start, laid out, and only has to be shown.</summary>
    private bool _isReady;
    private int _opened;
    private readonly DispatcherTimer _soon = new() { Interval = TimeSpan.FromMilliseconds(400) };

    /// <summary>Not at once: after a copy the next one often follows, and after closing the program below comes first.</summary>
    private void PrepareSoon()
    {
        _isReady = false;
        _soon.Stop();
        _soon.Start();
    }

    /// <summary>
    /// Makes the first rows while nobody waits, and without a window on the screen, after each copy and each closing. Then
    /// the shortcut only has to show them.
    /// </summary>
    public void Prepare()
    {
        _soon.Stop();
        if (IsVisible)
            return;
        Reset();
        ApplyScale();
        WindowPlacement.MoveTo(this, System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position).WorkingArea);
        Refresh(selectFirst: true, atOnce: true);
        var size = new System.Windows.Size(Width, Height);
        _content.Measure(size);
        _content.Arrange(new Rect(0, 0, size.Width, size.Height));
        _content.UpdateLayout();
        _isReady = _shown.Count > 0;
    }

    private void Reset()
    {
        _marked.Clear();
        (_group, _app, _days) = (null, null, 0);
        SetFilter(PickerFilter.All);
        if (_search.Text.Length > 0)
            _search.Text = "";
    }

    /// <summary>After it was edited or made in another window: back in the list, with this one chosen.</summary>
    public void OpenAt(PasteTarget target, long id, History.Former? former = null)
    {
        Open(target);
        if (_running.History.Find(id) is not { } entry)
            return;
        SetFilter(entry.IsSnippet ? PickerFilter.Snippets : PickerFilter.All);
        Refresh(selectFirst: true, atOnce: true);
        if (IndexOf(_shown, id) is >= 0 and var at)
            Select(at);
        _note = Parts.T("Saved");
        if (former is not null)
        {
            _deleted.Add((null, former));
            _note += "  ·  " + Parts.T("{0} brings the old text back", HotkeyFormatter.Shown("Ctrl+Z"));
        }

        ShowStatus();
    }

    // For pictures of it and tests
    internal void TypeForPicture(string text) => _search.Text = text;
    internal void SelectForPicture(ClipKind kind, string start)
    {
        for (int i = 0; i < _shown.Count; i++)
            if (_shown[i].Kind == kind && !_shown[i].IsSensitive && _shown[i].Text.StartsWith(start, StringComparison.Ordinal))
            {
                Select(i);
                return;
            }
    }

    internal void FilterForPicture(PickerFilter filter)
    {
        SetFilter(filter);
        Refresh(selectFirst: true, atOnce: true);
    }

    /// <summary>The menu of the chosen copy, with one of its own menus open.</summary>
    internal void MenuForPicture(string inside)
    {
        if (_list.SelectedItem is not PickerRow row)
            return;
        var menu = MenuFor(row.Entry);
        OpenMenu(menu, row);
        if (menu.Items.OfType<MenuItem>().FirstOrDefault(item => item.Header as string == Parts.T(inside)) is { } more)
            more.IsSubmenuOpen = true;
    }

    internal void MarkForPicture(int count)
    {
        _marked.AddRange(_shown.Where(entry => !entry.IsSnippet).Take(count).Select(entry => entry.Id));
        ShowMarks();
    }

    public void Dismiss()
    {
        if (!IsVisible)
            return;
        KeepSize();
        StopCycling();
        if (_menu is { } menu)
            menu.IsOpen = false;
        Hide();
        (_sayDeleted, _note) = (false, null);
        if (_deleted.Count > 0)
            _forget.Start();
        _preview.Clear();
        _version++;
        (_searches, _afterSearch) = (false, null);
        _shown = [];
        _from = 0;
        _list.Items.Clear(); // the pictures in it take the most room
        PrepareSoon();
        _running.RestSoon();
    }

    private void ApplyScale()
    {
        double scale = UiScale.Current;
        UiScale.ApplyToWindow(this, _content, scaleWindowBounds: false);
        var settings = _running.Settings.Current;
        bool large = settings.ShowPreview;
        _preview.Visibility = large ? Visibility.Visible : Visibility.Collapsed;
        _previewRoom.Width = large ? new GridLength(PreviewShare, GridUnitType.Star) : new GridLength(0);
        ((TextBlock)_large.Content!).SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush"); // the ground says that it is on, because the accent color can be gray
        _large.SetResourceReference(BackgroundProperty, large ? "SubtleFillColorSecondaryBrush" : "SubtleFillColorTransparentBrush");
        AutomationProperties.SetHelpText(_large, large ? Parts.T("Selected") : "");
        MinWidth = (LeastWidth + (large ? PreviewWidth : 0)) * scale;
        MinHeight = 300 * scale;
        Width = ((settings.WindowWidth > 0 ? Math.Max(LeastWidth, settings.WindowWidth) : FullWidth) + (large ? PreviewWidth : 0)) * scale;
        Height = (settings.WindowHeight > 0 ? Math.Max(300, settings.WindowHeight) : FullHeight) * scale;
    }

    /// <summary>The size it got on this screen, to know whether someone pulled at its edges.</summary>
    private System.Windows.Size _given;

    /// <summary>The next time it is as large as it was made now.</summary>
    private void KeepSize()
    {
        if (_given.Width <= 0 || Math.Abs(ActualWidth - _given.Width) < 3 && Math.Abs(ActualHeight - _given.Height) < 3)
            return;
        double scale = UiScale.Current, width = ActualWidth / scale - (_running.Settings.Current.ShowPreview ? PreviewWidth : 0), height = ActualHeight / scale;
        bool wider = Math.Abs(ActualWidth - _given.Width) >= 3, higher = Math.Abs(ActualHeight - _given.Height) >= 3;
        _given = new System.Windows.Size(ActualWidth, ActualHeight);
        _running.Settings.Change(all =>
        {
            if (wider)
                all.WindowWidth = Math.Round(width);
            if (higher)
                all.WindowHeight = Math.Round(height);
        });
    }

    private void TogglePreview()
    {
        KeepSize();
        double left = Left, top = Top;
        _running.Settings.Change(all => all.ShowPreview = !all.ShowPreview);
        double height = ActualHeight;
        ApplyScale();
        var area = WindowPlacement.WorkAreaOf(this);
        Width = Math.Min(Width, area.Width - 16);
        Height = height;
        _given = new System.Windows.Size(Width, Height);
        // It grows to the right, and moves to the left where there is no room.
        WindowPlacement.Put(this, Math.Clamp(left, area.Left + 8, Math.Max(area.Left + 8, area.Right - Width - 8)), top);
        if (_running.Settings.Current.ShowPreview)
            _preview.Show(Selected, _search.Text);
        else
            _preview.Clear();
        _search.Focus();
    }

    // Holding the keys of the shortcut and pressing the last one again goes down the list, and letting go pastes.

    private readonly DispatcherTimer _held = new() { Interval = TimeSpan.FromMilliseconds(25) };
    private bool _cycled;

    /// <summary>The shortcut was pressed, and its keys are still down. False where a program can't know that.</summary>
    public void WatchKeys()
    {
        _cycled = false;
        if (_running.Paster.IsAnyModifierDown != true)
            return;
        if (_held.Tag is null)
        {
            _held.Tag = this;
            _held.Tick += (_, _) =>
            {
                if (_running.Paster.IsAnyModifierDown == true)
                    return;
                bool pastes = _cycled && IsVisible;
                StopCycling();
                if (pastes)
                    WhenFound(() => PasteSelected());
            };
        }

        _held.Start();
    }

    /// <summary>The shortcut again while this is open. False when its keys were let go before, and then it closes.</summary>
    public bool CycleNext()
    {
        if (!_held.IsEnabled || !IsVisible)
            return false;
        _cycled = true;
        Move(1, wrap: true);
        return true;
    }

    private void StopCycling()
    {
        _held.Stop();
        _cycled = false;
    }

    private void Place(PasteTarget target)
    {
        var place = _running.Settings.Current.Place;
        var pointer = System.Windows.Forms.Cursor.Position;
        // Some programs say nothing about their text cursor. Then next to the mouse is the best guess.
        var at = place == PopupPlace.Text && target.Caret is { } caret ? new Rectangle(caret.X, caret.Y, Math.Max(1, caret.Width), Math.Max(1, caret.Height)) : new Rectangle(pointer, new System.Drawing.Size(1, 1));
        var area = System.Windows.Forms.Screen.FromPoint(at.Location).WorkingArea;
        var room = WindowPlacement.MoveTo(this, area);
        var units = WindowPlacement.ToUnitsOf(this, at);
        (Width, Height) = (Math.Min(Width, room.Width - 16), Math.Min(Height, room.Height - 16));
        _given = new System.Windows.Size(Width, Height);
        var (left, top) = place == PopupPlace.Center
            ? (room.Left + (room.Width - Width) / 2, room.Top + (room.Height - Height) / 2)
            : NextTo(units, room, Width, Height);
        WindowPlacement.Put(this, left, top);
    }

    /// <summary>Below what is typed, or above it where there is no room below. It never covers it, if that can be helped.</summary>
    internal static (double Left, double Top) NextTo(Rect at, Rect room, double width, double height)
    {
        const double gap = 8, edge = 8;
        double left = Math.Clamp(at.Left, room.Left + edge, Math.Max(room.Left + edge, room.Right - width - edge));
        double below = at.Bottom + gap, above = at.Top - gap - height;
        if (below + height <= room.Bottom - edge)
            return (left, below);
        if (above >= room.Top + edge)
            return (left, above);
        // Neither fits: beside it.
        double top = Math.Clamp(at.Top - height / 2, room.Top + edge, Math.Max(room.Top + edge, room.Bottom - height - edge));
        double right = at.Right + gap;
        if (right + width <= room.Right - edge)
            return (right, top);
        return (Math.Max(room.Left + edge, at.Left - gap - width), top);
    }

    // What is shown

    private int _isStale;

    /// <summary>Many copies in a row fill the list once.</summary>
    private void HistoryChanged()
    {
        if (Interlocked.Exchange(ref _isStale, 1) == 0)
            Dispatcher.BeginInvoke(() =>
            {
                Volatile.Write(ref _isStale, 0);
                if (IsVisible)
                    Refresh();
                else
                    PrepareSoon();
            });
    }

    private void SettingsChanged() => Dispatcher.BeginInvoke(() =>
    {
        ShowPause();
        if (!IsVisible)
            PrepareSoon();
    });

    private void ShowPause()
    {
        bool paused = _running.Settings.Current.IsPausedNow;
        ((TextBlock)_pause.Content!).Text = paused ? "\uE768" : "\uE769";
        string name = Parts.T(paused ? "Resume" : "Pause");
        _pause.ToolTip = name;
        AutomationProperties.SetName(_pause, name);
        ShowStatus();
    }

    private void Choose(PickerFilter filter)
    {
        SetFilter(filter);
        Refresh(selectFirst: true);
        _search.Focus();
    }

    private void SetFilter(PickerFilter filter)
    {
        _filter = filter;
        foreach (var (which, button) in _filters)
            button.IsChosen = which == filter;
        _plus.Visibility = filter == PickerFilter.Snippets ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>By app, by group, and by day. They go together with each other, with the icons, and with the search.</summary>
    private void OpenFilters()
    {
        var menu = Parts.Menu();
        MenuItem Add(string text, bool isOn, Action choose, bool isTranslated = false)
        {
            var item = Parts.Item(text, () =>
            {
                choose();
                ShowFiltered();
            }, isTranslated: isTranslated);
            item.IsChecked = isOn;
            menu.Items.Add(item);
            return item;
        }

        void Part(string name)
        {
            if (menu.Items.Count > 0)
                menu.Items.Add(new Separator());
            var heading = Parts.Item(name);
            heading.IsEnabled = false;
            menu.Items.Add(heading);
        }

        if (IsFiltered)
            Add("Show everything", false, () => (_group, _app, _days) = (null, null, 0));
        var entries = _running.History.Entries;
        var apps = entries.Where(entry => !entry.IsSnippet && entry.SourceApp is { Length: > 0 }).GroupBy(entry => entry.SourceApp!, StringComparer.OrdinalIgnoreCase).OrderByDescending(app => app.Count()).ToArray();
        if (apps.Length > 0)
            Part("Copied in");
        foreach (var app in apps.Take(8).OrderBy(app => EntryLook.AppName(app.Key), StringComparer.CurrentCultureIgnoreCase))
            Add(EntryLook.AppName(app.Key), app.Key.Equals(_app, StringComparison.OrdinalIgnoreCase), () => _app = app.Key.Equals(_app, StringComparison.OrdinalIgnoreCase) ? null : app.Key, isTranslated: true);
        if (apps.Length > 8)
        {
            var more = Parts.Item("More apps");
            foreach (var app in apps.Skip(8).Take(40).OrderBy(app => EntryLook.AppName(app.Key), StringComparer.CurrentCultureIgnoreCase))
                more.Items.Add(Parts.Item(EntryLook.AppName(app.Key), () =>
                {
                    _app = app.Key;
                    ShowFiltered();
                }, isTranslated: true));
            menu.Items.Add(more);
        }

        var groups = _running.History.Groups;
        if (groups.Count > 0)
            Part("Group");
        foreach (var group in groups)
        {
            bool isOn = string.Equals(group, _group, StringComparison.CurrentCultureIgnoreCase);
            Add(group, isOn, () => _group = isOn ? null : group, isTranslated: true);
        }

        Part("Copied");
        foreach (var (days, name) in Days)
            Add(name, _days == days, () => _days = _days == days ? 0 : days);
        OpenMenu(menu, _more);
    }

    private static readonly (int Days, string Name)[] Days = [(1, "Today"), (7, "The last 7 days"), (30, "The last 30 days")];
    private bool IsFiltered => _group is not null || _app is not null || _days > 0;

    private void ShowFiltered()
    {
        Refresh(selectFirst: true);
        _search.Focus();
    }

    /// <summary>What was chosen besides the icons, in words.</summary>
    private string FilterName() => string.Join(", ", new[] { _app is { } app ? EntryLook.AppName(app) : null, _group, _days > 0 ? Parts.T(Days.First(one => one.Days == _days).Name) : null }.OfType<string>());

    private bool Matches(ClipEntry entry)
    {
        if (_group is not null && !string.Equals(entry.Group, _group, StringComparison.CurrentCultureIgnoreCase))
            return false;
        if (_app is not null && !_app.Equals(entry.SourceApp, StringComparison.OrdinalIgnoreCase))
            return false;
        if (_days > 0 && (entry.IsSnippet || entry.Added.ToLocalTime().Date <= DateTime.Now.Date.AddDays(-_days)))
            return false;
        return _filter switch
        {
            PickerFilter.All => !entry.IsSnippet || _group is not null,
            PickerFilter.Snippets => entry.IsSnippet,
            PickerFilter.Pinned => entry.IsPinned,
            _ => !entry.IsSnippet && entry.Kind == _filter switch
            {
                PickerFilter.Links => ClipKind.Link,
                PickerFilter.Pictures => ClipKind.Image,
                PickerFilter.Files => ClipKind.Files,
                PickerFilter.Colors => ClipKind.Color,
                _ => ClipKind.Text
            }
        };
    }

    private bool _searches, _fills;
    private Action? _afterSearch;

    /// <summary>Whoever types quickly presses Enter before a large history is searched. It means what is found, not what was there before.</summary>
    private void WhenFound(Action does)
    {
        if (_searches)
            _afterSearch = does;
        else
            does();
    }

    private void Refresh(bool selectFirst = false, bool atOnce = false, long? select = null)
    {
        int version = ++_version;
        var entries = _running.History.Entries;
        string query = _search.Text;
        long? before = selectFirst ? null : select ?? Selected?.Id;
        // Typing searches the snippets too. Someone who looks for a word does not care which of the two it is.
        bool everything = query.Trim().Length > 0 && _filter == PickerFilter.All && !IsFiltered;
        bool pinnedFirst = _running.Settings.Current.PinnedFirst;

        IReadOnlyList<ClipEntry> Find()
        {
            IReadOnlyList<ClipEntry> some = everything ? entries : [.. entries.Where(Matches)];
            if (query.Trim().Length == 0 && (pinnedFirst && _filter == PickerFilter.All || _filter == PickerFilter.Pinned || _group is not null))
                return [.. History.InOrder(some.Where(entry => entry.IsPinned)), .. some.Where(entry => !entry.IsPinned)];
            return query.Trim().Length == 0 ? some : [.. Searcher.Find(some, query, _running.History).Select(hit => hit.Entry)];
        }

        if (atOnce || query.Trim().Length == 0 || entries.Count < 300 && !entries.Any(entry => entry.IsCut))
        {
            Fill(Find(), before);
            return;
        }

        _searches = true;
        Task.Run(Find).ContinueWith(found => Dispatcher.BeginInvoke(() =>
        {
            if (version != _version)
                return;
            if (found.IsCompletedSuccessfully)
                Fill(found.Result, before);
            else
            {
                Log.Error("search", found.Exception!);
                Fill([], null);
            }
        }), TaskScheduler.Default);
    }

    private void Fill(IReadOnlyList<ClipEntry> entries, long? selected)
    {
        _version++; // pictures of the last list are not wanted any more
        // The newest is what someone wants most of the time, also when pinned ones are above it.
        _onTop = _running.Settings.Current.PinnedFirst && _filter == PickerFilter.All && _search.Text.Trim().Length == 0 ? entries.TakeWhile(entry => entry.IsPinned).Count() : 0;
        int index = selected is { } id ? IndexOf(entries, id) : _onTop < entries.Count ? _onTop : 0;
        if (index < 0)
            index = Math.Min(Math.Max(0, At), entries.Count - 1);
        _shown = entries;
        _fills = true; // the preview would go away and come back
        _marked.RemoveAll(mark => _running.History.Find(mark) is null);
        ShowFrom(index < FarAway ? 0 : index - NextPage, Math.Max(FirstPage, index < FarAway ? index + 1 : NextPage * 2));
        _list.SelectedIndex = entries.Count == 0 ? -1 : index - _from;
        // It would stay as far down as the last list was: a row without a place yet can't be scrolled to.
        if (selected is null)
            _scroller?.ScrollToTop();
        if (selected is not null || _onTop > 0)
        {
            if (IsVisible)
                _list.UpdateLayout();
            (_list.SelectedItem as PickerRow)?.BringIntoView();
        }

        _fills = false;
        SelectionMoved();
        // The rest of the page, as after opening. With only the first rows the scroll bar would be much too long.
        if (IsVisible && _search.Text.Length == 0 && _version is var filled)
            Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
            {
                if (filled == _version && IsVisible)
                    ShowMore(NextPage);
            });
        _more.SetResourceReference(Control.ForegroundProperty, IsFiltered ? "AccentTextFillColorPrimaryBrush" : "TextFillColorPrimaryBrush");
        ((TextBlock)_more.Content!).SetResourceReference(TextBlock.ForegroundProperty, IsFiltered ? "AccentTextFillColorPrimaryBrush" : "TextFillColorPrimaryBrush");
        // Also a ground, because the accent color is gray on some computers.
        _more.SetResourceReference(BackgroundProperty, IsFiltered ? "SubtleFillColorSecondaryBrush" : "SubtleFillColorTransparentBrush");
        AutomationProperties.SetHelpText(_more, FilterName());

        var (title, more) = entries.Count > 0 ? ("", "")
            : _running.Keeper.Clipboard.Problem is { } problem && _running.History.Entries.Count == 0 ? ("Not every copy can be kept here", problem)
            : _search.Text.Trim().Length > 0 ? ("No copies match your search", "")
            : _filter switch
            {
                _ when IsFiltered => ("Nothing here yet", "The filter at the top right hides the rest."),
                PickerFilter.All => ("No copies yet", "Copy something, and it shows up here."),
                PickerFilter.Snippets => ("No snippets yet", "An address, a reply, or a signature. Ctrl+S makes one out of a copy."),
                PickerFilter.Pinned => ("Nothing pinned yet", "Select a copy and press Ctrl+P. It stays until you unpin it."),
                PickerFilter.Links => ("No links yet", "Links you copy show up here."),
                PickerFilter.Pictures => ("No pictures yet", "Pictures and screenshots you copy show up here."),
                PickerFilter.Files => ("No files yet", "Files you copy show up here."),
                PickerFilter.Colors => ("No colors yet", "Color codes you copy, like #0A7D45, show up here."),
                _ => ("Nothing here yet", "")
            };
        _empty.Text = title.Length > 0 ? Parts.T(title) : "";
        _emptyMore.Text = more.Length > 0 ? Parts.T(more).Replace("Ctrl+P", HotkeyFormatter.Shown("Ctrl+P")).Replace("Ctrl+S", HotkeyFormatter.Shown("Ctrl+S")) : "";
        _emptyMore.Visibility = more.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _newSnippet.Visibility = title == "No snippets yet" ? Visibility.Visible : Visibility.Collapsed;
        ShowStatus();
        _searches = false;
        (var next, _afterSearch) = (_afterSearch, null);
        next?.Invoke();
    }

    private static int IndexOf(IReadOnlyList<ClipEntry> entries, long id)
    {
        for (int i = 0; i < entries.Count; i++)
            if (entries[i].Id == id)
                return i;
        return -1;
    }

    // The list has the rows of some copies in a row, because those of a whole long history would take seconds and a lot of
    // memory. Going far away, such as with End, starts anew there.

    private const int FarAway = 200;
    private ScrollViewer? _scroller;

    /// <summary>The place in _shown of the first row in the list.</summary>
    private int _from;
    private int Until => _from + _list.Items.Count;

    /// <summary>The place in _shown of what is selected, or -1.</summary>
    private int At => _list.SelectedIndex < 0 ? -1 : _from + _list.SelectedIndex;

    private void ShowFrom(int from, int count)
    {
        _list.Items.Clear();
        _from = Math.Max(0, from);
        ShowMore(count);
    }

    private void ShowMore(int count)
    {
        int from = Until, to = Math.Min(_shown.Count, from + count);
        if (from >= to || !(IsVisible || _list.Items.Count == 0))
            return;
        Put(from, to, _list.Items.Count);
    }

    /// <summary>The same upwards. What is in view stays where it is.</summary>
    private void ShowEarlier(int count)
    {
        int to = _from, from = Math.Max(0, to - count);
        if (from >= to)
            return;
        double height = _scroller?.ExtentHeight ?? 0, offset = _scroller?.VerticalOffset ?? 0;
        _from = from;
        Put(from, to, 0);
        _list.UpdateLayout();
        _scroller?.ScrollToVerticalOffset(offset + _scroller.ExtentHeight - height);
    }

    /// <summary>Selects the copy with this place in _shown, and makes its row if there is none.</summary>
    private void Select(int at)
    {
        if (at < _from - FarAway || at >= Until + FarAway)
            ShowFrom(at - NextPage, NextPage * 2);
        else if (at < _from)
            ShowEarlier(_from - at + NextPage);
        else if (at >= Until)
            ShowMore(at - Until + NextPage);
        _list.SelectedIndex = at - _from;
        if (_list.SelectedItem is not PickerRow row)
            return;
        _list.UpdateLayout(); // a new row has no place yet that could be scrolled to
        row.BringIntoView();
    }

    private void Put(int from, int to, int place)
    {
        var now = DateTime.Now;
        for (int i = from; i < to; i++)
        {
            var row = new PickerRow(_shown[i], now, i - _onTop, this, _search.Text);
            row.ShowMark(_marked.IndexOf(_shown[i].Id));
            _list.Items.Insert(place++, row);
        }

        LoadPictures(_shown.Skip(from).Take(to - from).Where(entry => entry.Kind == ClipKind.Image || PictureFile(entry) is not null).ToArray(), _version);
        if (_search.Text.Trim() is { Length: > 0 } query)
            LoadWords(_shown.Skip(from).Take(to - from).Where(entry => entry is { IsCut: true, IsSensitive: false }).ToArray(), query, _version);
    }

    /// <summary>What was found can be far behind the start of a long text, and that start is all a row has.</summary>
    private void LoadWords(ClipEntry[] entries, string query, int version)
    {
        if (entries.Length > 0)
            Task.Run(() =>
            {
                foreach (var entry in entries)
                    if (version == _version && !(TextRules.PlaceOf(entry.Text, query, out bool hasAll) is not null && hasAll) && TextRules.Around(_running.History.WholeText(entry), query, 120) is { } around)
                        OnRow(entry.Id, version, row => row.ShowWords(around, query));
            });
    }

    private void OnRow(long id, int version, Action<PickerRow> work) => Dispatcher.BeginInvoke(() =>
    {
        if (version == _version && _list.Items.OfType<PickerRow>().FirstOrDefault(row => row.Entry.Id == id) is { } row)
            work(row);
    });

    /// <summary>The path of a copied file that is a picture, so that it can be shown. Null for others, and for those in a network.</summary>
    internal static string? PictureFile(ClipEntry entry) => entry is { Kind: ClipKind.Files, IsCut: false } && !entry.Text.Contains('\n') && entry.Text.Trim() is var path && !path.StartsWith(@"\\", StringComparison.Ordinal)
        && System.IO.Path.GetExtension(path).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".gif" or ".bmp" or ".webp" ? path : null;

    /// <summary>Null when it is gone, or too large to be read just for the list.</summary>
    internal static byte[]? ReadPicture(string path)
    {
        try
        {
            return new System.IO.FileInfo(path) is { Exists: true, Length: > 0 and < 30_000_000 } ? System.IO.File.ReadAllBytes(path) : null;
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    private void LoadPictures(ClipEntry[] entries, int version)
    {
        if (entries.Length > 0)
            Task.Run(() =>
            {
                foreach (var entry in entries)
                {
                    if (version != _version)
                        return;
                    if ((PictureFile(entry) is { } path ? ReadPicture(path) : _running.History.LoadThumbnail(entry.Id)) is { } data && PickerRow.Decode(data) is { } picture)
                        OnRow(entry.Id, version, row => row.ShowPicture(picture));
                }
            });
    }

    private void ShowStatus()
    {
        var settings = _running.Settings.Current;
        string? problem = _running.Keeper.Clipboard.Problem;
        _status.ToolTip = problem is null ? null : Parts.T(problem);
        _status.Text = _note is { } note ? note
            : _deleted is [.., (not null, _) and var last] && !_typedSince && _sayDeleted ? Parts.Count(last.Deleted.Items.Count, "Deleted", "{0} deleted") + "  ·  " + Parts.T("{0} brings it back", HotkeyFormatter.Shown("Ctrl+Z"))
            : _marked.Count > 0 ? Parts.Count(_marked.Count, "1 marked", "{0} marked") + "  ·  " + Parts.T("Enter pastes them in this order")
            : settings.IsPausedNow ? settings.PausedUntil is { } until ? Parts.T("Paused until {0}", until.ToLocalTime().ToString("t", LocalizationService.CurrentCulture)) : Parts.T("Paused. New copies are not kept.")
            : problem is not null ? Parts.T("Not every copy can be kept here")
            : IsFiltered ? FilterName() + "  ·  " + _shown.Count.ToString("N0", LocalizationService.CurrentCulture)
            : _shown.Count == 0 ? "" : _filter == PickerFilter.Snippets ? Parts.Count(_shown.Count, "1 snippet", "{0} snippets") : Parts.Count(_shown.Count, "1 copy", "{0} copies");
    }

    // Selecting

    private ClipEntry? Selected => (_list.SelectedItem as PickerRow)?.Entry;

    private void SelectionMoved()
    {
        if (!IsVisible || _fills)
            return;
        if (_running.Settings.Current.ShowPreview)
            _preview.Show(Selected, _search.Text);
        if (Selected is not { } entry)
            return;
        // The keyboard stays in the search box, so screen readers are told what is selected.
        _spoken.Text = EntryLook.SpokenOf(entry, DateTime.Now);
        SayAloud(_spoken);
    }

    static partial void SayAloud(TextBlock text);

    /// <summary>The rows have different heights, and Windows would scroll by whole rows.</summary>
    static partial void ScrollByPixels(ListBox list);

    private void Move(int by, bool wrap = false)
    {
        if (_shown.Count == 0)
            return;
        int at = At, to = at + by;
        if (wrap && at == 0 && by == -1)
            to = Until - 1;
        else if (wrap && at == _shown.Count - 1 && by == 1)
            to = 0;
        Select(Math.Clamp(to, 0, _shown.Count - 1));
    }

    private void Mark(long id)
    {
        if (!_marked.Remove(id))
            _marked.Add(id);
        ShowMarks();
    }

    private void ShowMarks()
    {
        foreach (var row in _list.Items.OfType<PickerRow>())
            row.ShowMark(_marked.IndexOf(row.Entry.Id));
        ShowStatus();
    }

    internal void RowClicked(PickerRow row)
    {
        _list.SelectedItem = row;
        _search.Focus();
        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
            Mark(row.Entry.Id);
        else if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
            PasteSelected(OtherWay());
        else
            PasteSelected();
    }

    internal void RowMenu(PickerRow row)
    {
        _list.SelectedItem = row;
        OpenMenu(MenuFor(row.Entry), null);
    }

    // Keys

    private void KeyPressed(object sender, KeyEventArgs e)
    {
        if (_note is not null)
        {
            _note = null;
            ShowStatus();
        }

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var held = Keyboard.Modifiers;
        bool control = held == ModifierKeys.Control, none = held == ModifierKeys.None, isEmpty = _search.Text.Length == 0;
        bool inSearch = _search.IsKeyboardFocusWithin;
        // Buttons reached with Tab keep their own keys.
        if (!inSearch && key is Key.Enter or Key.Space && Keyboard.FocusedElement is System.Windows.Controls.Primitives.ButtonBase)
            return;

        int digit = key is >= Key.D1 and <= Key.D9 ? key - Key.D0 : key is >= Key.NumPad1 and <= Key.NumPad9 ? key - Key.NumPad0 : 0;
        bool digitPlain = digit > 0 && held == (ModifierKeys.Control | ModifierKeys.Shift);
        bool digitPastes = digit > 0 && (control || digitPlain || none && isEmpty && _running.Settings.Current.NumbersPaste);
        e.Handled = true;
        switch (key)
        {
            case Key.Escape when _menu is { } menu: menu.IsOpen = false; break;
            case Key.Escape when _marked.Count > 0: _marked.Clear(); ShowMarks(); break;
            case Key.Escape: Dismiss(); break;
            case Key.Enter when control: WhenFound(() => PasteSelected(EnterDoes.Copy)); break;
            case Key.Enter when held == ModifierKeys.Shift: WhenFound(() => PasteSelected(OtherWay())); break;
            case Key.Enter when none: WhenFound(() => PasteSelected()); break;
            case Key.Enter when held == ModifierKeys.Alt: WhenFound(() => PasteSelected(staysOpen: true)); break;
            case Key.Down when none: Move(1, wrap: true); break;
            case Key.Up when none: Move(-1, wrap: true); break;
            case Key.Down or Key.Up when held == ModifierKeys.Shift && Selected is { } from:
                if (!_marked.Contains(from.Id))
                    Mark(from.Id);
                Move(key == Key.Down ? 1 : -1);
                if (Selected is { } reached && !_marked.Contains(reached.Id))
                    Mark(reached.Id);
                break;
            case Key.PageDown: Move(7); break;
            case Key.PageUp: Move(-7); break;
            case Key.Home when control || isEmpty && none: Move(-_shown.Count); break;
            case Key.End when control || isEmpty && none: Move(_shown.Count); break;
            case Key.Left or Key.Right when none && isEmpty && inSearch: NextFilter(key == Key.Right != LocalizationService.ReadsFromTheRight ? 1 : -1); break;
            case Key.Tab when control: NextFilter(1); break;
            case Key.Tab when held == (ModifierKeys.Control | ModifierKeys.Shift): NextFilter(-1); break;
            // An empty box has no use for a space at its start.
            case Key.Space when none && isEmpty && inSearch: TogglePreview(); break;
            case Key.F when control: OpenFilters(); break;
            case Key.F2 when none: WhenFound(NameSelected); break;
            case Key.G when control: WhenFound(ShowAmongOthers); break;
            case Key.O when control: WhenFound(OpenSelected); break;
            case Key.N when control: NewSnippet(); break;
            case Key.Up or Key.Down when held == ModifierKeys.Alt && Selected is { IsPinned: true } pinned:
                _running.History.MovePinned(pinned.Id, key == Key.Up ? -1 : 1);
                Refresh();
                break;
            case Key.Space when control: WhenFound(() => { if (Selected is { } marked) Mark(marked.Id); }); break;
            case Key.Delete when control || none && _search.CaretIndex >= _search.Text.Length && _search.SelectionLength == 0: WhenFound(DeleteSelected); break;
            // A Mac has only the one that OddSnap calls Backspace.
            case Key.Back when control && isEmpty: DeleteSelected(); break;
            case Key.P when control: WhenFound(PinSelected); break;
            case Key.E when control: WhenFound(EditSelected); break;
            case Key.S when control: WhenFound(SaveAsSnippet); break;
            case Key.Z when control && _deleted.Count > 0 && !_typedSince: Undo(); break;
            case Key.C when control && _search.SelectionLength == 0: WhenFound(() => PasteSelected(EnterDoes.Copy)); break;
            case Key.OemComma when control: _running.ShowSettings(); break;
            case Key.Apps or Key.F10 when key == Key.Apps || held == ModifierKeys.Shift:
                if (_list.SelectedItem is PickerRow row)
                    OpenMenu(MenuFor(row.Entry), row);
                break;
            default:
                if (digitPastes && (_searches || digit <= _shown.Count - _onTop))
                    WhenFound(() =>
                    {
                        if (digit > _shown.Count - _onTop)
                            return;
                        Select(digit - 1 + _onTop);
                        _marked.Clear();
                        PasteSelected(digitPlain ? OtherWay() : null);
                    });
                else
                {
                    e.Handled = false;
                    // Typing goes into the search box from wherever the keyboard is.
                    if (!inSearch && (none || held == ModifierKeys.Shift) && key is >= Key.D0 and <= Key.Z)
                        _search.Focus();
                }

                break;
        }
    }

    private void NextFilter(int by)
    {
        int at = Array.FindIndex(Filters, one => one.Filter == _filter);
        Choose(Filters[(at + by + Filters.Length) % Filters.Length].Filter);
    }
}

/// <summary>One of the icons above the list. The chosen one is in the accent color, as the tabs of OddSnap's history.</summary>
internal sealed class FilterButton
{
    private readonly Button _button;
    private bool _isChosen;

    public FilterButton(string glyph, string name, Action clicked)
    {
        _button = Parts.IconButton(glyph, name, clicked);
        _button.Width = 36;
        _button.Focusable = false; // Left, Right and Ctrl+Tab are for them
        _button.Margin = new Thickness(0, 0, 4, 0);
        var line = new Border { Width = 16, Height = 3, CornerRadius = new CornerRadius(1.5), VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 4, 0), IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        line.SetResourceReference(Border.BackgroundProperty, "AccentFillColorDefaultBrush");
        Root = new Grid { Children = { _button, line } };
        _line = line;
        Show();
    }

    private readonly Border _line;
    public Grid Root { get; }

    public bool IsChosen
    {
        get => _isChosen;
        set
        {
            if (_isChosen == value)
                return;
            _isChosen = value;
            Show();
        }
    }

    private void Show()
    {
        _button.SetResourceReference(Control.ForegroundProperty, _isChosen ? "TextFillColorPrimaryBrush" : "TextFillColorSecondaryBrush");
        ((TextBlock)_button.Content!).SetResourceReference(TextBlock.ForegroundProperty, _isChosen ? "TextFillColorPrimaryBrush" : "TextFillColorSecondaryBrush");
        _line.Visibility = _isChosen ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetHelpText(_button, _isChosen ? Parts.T("Selected") : "");
    }
}
