using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using OddClipboard.Platform;
using OddClipboard.Services;
using OddSnap.Helpers;
using OddSnap.Services;
using OddSnap.UI;
using Button = Wpf.Ui.Controls.Button;
using TextBox = Wpf.Ui.Controls.TextBox;

namespace OddClipboard.UI;

/// <summary>Changes a copy before it is pasted, or a snippet for good.</summary>
internal sealed class EditWindow : Window
{
    /// <summary>What it can show within a few seconds.</summary>
    internal const int MostLetters = 2_000_000;

    private readonly Running _running;
    private readonly ClipEntry? _entry;
    private readonly bool _isSnippet;
    private readonly PasteTarget? _target;
    private readonly TextBox _text, _title, _group;
    private readonly TextBlock _count = Parts.Line("", Sizes.SmallText, "TextFillColorSecondaryBrush");
    private readonly Button _paste, _save, _change, _insert;
    private (uint Modifiers, uint Key) _keys;
    private string _saved;

    /// <param name="entry">The one to change, or null for a new snippet.</param>
    /// <param name="target">Where it can be pasted, or null when it was opened from the settings.</param>
    public EditWindow(Running running, ClipEntry? entry, string text, PasteTarget? target, bool isSnippet = false)
    {
        (_running, _entry, _target, _isSnippet) = (running, entry, target, isSnippet || entry?.IsSnippet == true);
        Title = Parts.T(_isSnippet ? entry is null ? "New snippet" : "Edit snippet" : "Edit copy");
        Width = 560;
        Height = _isSnippet ? 520 : 420;
        MinWidth = 420;
        MinHeight = 320;
        ResizeMode = ResizeMode.CanResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = UiChrome.UiFontFamily;
        Icon = AppLogo.Icon;
        SetResourceReference(BackgroundProperty, "SolidBackgroundFillColorBaseBrush");
        SetResourceReference(ForegroundProperty, "TextFillColorPrimaryBrush");
        OddSnapWindowChrome.BlendTitleBar(this);
        WindowReveal.ShowWhenDrawn(this);

        TextBox Field(string label, string value, int limit) => Named(new TextBox { Text = value, PlaceholderText = Parts.T(label), Height = Sizes.ControlHeight, FontSize = Sizes.Text, MaxLength = limit, Padding = new Thickness(12, 4, 12, 4), VerticalContentAlignment = VerticalAlignment.Center }, label);
        TextBox Named(TextBox box, string label)
        {
            AutomationProperties.SetName(box, Parts.T(label));
            return box;
        }

        _title = Field("Name", entry?.Title ?? "", 80);
        _group = Field("Group", entry?.Group ?? "", 80);
        _text = Named(new TextBox
        {
            Text = text, AcceptsReturn = true, TextAlignment = TextAlignment.Left, AcceptsTab = false, TextWrapping = TextWrapping.Wrap, FontSize = Sizes.Text, Padding = new Thickness(12, 8, 12, 8), VerticalContentAlignment = VerticalAlignment.Top,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, ClearButtonEnabled = false, PlaceholderText = Parts.T("Text")
        }, "Text");
        _keys = entry is null ? default : (entry.KeyModifiers, entry.Key);
        _saved = State();

        var layout = new Grid();
        foreach (var height in (GridLength[])[GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto])
            layout.RowDefinitions.Add(new RowDefinition { Height = height });
        void Put(UIElement part, int row)
        {
            Grid.SetRow(part, row);
            layout.Children.Add(part);
        }

        if (_isSnippet)
        {
            var names = new Grid { Margin = new Thickness(Sizes.WindowEdge, 8, Sizes.WindowEdge, 8) };
            names.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
            names.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            names.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            names.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            names.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            names.Children.Add(_title);
            Grid.SetColumn(_group, 2);
            names.Children.Add(_group);
            var keys = ShortcutBox.Create("Shortcut", () => _keys, (modifiers, key) => _keys = IsFree(modifiers, key) ? (modifiers, key) : _keys, (modifiers, key) => ShortcutBox.ProblemOf(_running.Settings.Current, "", modifiers, key) ?? OtherWith(modifiers, key), text =>
            {
                if (text.Length > 0 || _isTold)
                    Tell(text);
                _isTold = false;
            }, empty: "No shortcut", then: () => _text!.Focus());
            keys.ToolTip = Parts.T("The shortcut that pastes it");
            Grid.SetColumn(keys, 4);
            names.Children.Add(keys);
            Put(names, 0);
        }

        _text.Margin = new Thickness(Sizes.WindowEdge, _isSnippet ? 0 : 8, Sizes.WindowEdge, 0);
        Put(_text, 1);
        var hint = _hint = Parts.Line(_isSnippet ? Parts.T("Blanks like {date} or {ask:Name} are filled in when it is pasted.") : Parts.T("The formatting goes when you save a change."), Sizes.SmallText, "TextFillColorSecondaryBrush", wraps: true);
        var below = new Grid { Margin = new Thickness(Sizes.WindowEdge, 8, Sizes.WindowEdge, 0) };
        below.ColumnDefinitions.Add(new ColumnDefinition());
        below.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        hint.Visibility = _isSnippet || entry?.IsFormatted == true ? Visibility.Visible : Visibility.Collapsed;
        below.Children.Add(hint);
        _count.Margin = new Thickness(16, 0, 0, 0);
        Grid.SetColumn(_count, 1);
        below.Children.Add(_count);
        Put(below, 2);

        _change = WindowParts.Answer("Change text", OpenChanges);
        _change.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
        _save = WindowParts.Answer("Save", () =>
        {
            SaveAndClose();
        }, does: true, tip: HotkeyFormatter.Shown("Ctrl+S"));
        _paste = WindowParts.Answer("Paste", Paste, tip: HotkeyFormatter.Shown("Ctrl+Enter"));
        _insert = WindowParts.Answer("Insert", OpenBlanks);
        _insert.Visibility = _isSnippet ? Visibility.Visible : Visibility.Collapsed;
        _insert.Margin = new Thickness(8, 0, 0, 0);
        var left = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Children = { _change, _insert } };
        Put(_target is null ? WindowParts.Footer(left, WindowParts.Answer("Cancel", Close), _save) : WindowParts.Footer(left, _paste, _save), 3);
        Content = layout;
        Parts.Read(this);
        UiScale.ApplyToWindow(this, layout, scaleWindowBounds: true);

        _text.TextChanged += (_, _) => Count();
        Count();
        Loaded += (_, _) =>
        {
            if (_isSnippet && _title.Text.Length == 0)
                _title.Focus();
            else
            {
                _text.Focus();
                _text.CaretIndex = _text.Text.Length;
            }
        };
        PreviewKeyDown += (_, e) =>
        {
            bool control = Keyboard.Modifiers == ModifierKeys.Control;
            if (e.Key == Key.Escape && _menu is { IsOpen: true } menu)
                menu.IsOpen = false;
            else if (e.Key == Key.Escape)
                Close();
            else if (e.Key == Key.S && control)
                SaveAndClose();
            else if (e.Key == Key.Enter && control && _target is not null)
                Paste();
            else
                return;
            e.Handled = true;
        };
        Closing += (_, e) =>
        {
            if (State() != _saved && !Confirm.Ask(this, "Close without saving?", "What you changed is lost.", "Close", "Keep editing"))
                e.Cancel = true;
        };
        Closed += (_, _) => _running.RestSoon();
    }

    private System.Windows.Controls.ContextMenu? _menu;
    private readonly TextBlock _hint;
    private bool _isTold;

    private string State() => _title.Text + "\0" + _group.Text + "\0" + _text.Text + "\0" + _keys;

    private void Tell(string text)
    {
        _hint.Text = text.Length > 0 ? text : Parts.T("Blanks like {date} or {ask:Name} are filled in when it is pasted.");
        _hint.SetResourceReference(TextBlock.ForegroundProperty, text.Length > 0 ? "SystemFillColorCautionBrush" : "TextFillColorSecondaryBrush");
    }

    /// <summary>Two snippets can't have the same shortcut, and the other one must not lose it without a word.</summary>
    private string? OtherWith(uint modifiers, uint key) => _running.History.SnippetWith(modifiers, key, _entry?.Id ?? 0) is { } other
        ? Parts.T("The snippet {0} already has {1}. Choose another one.", EntryLook.TitleOf(other), HotkeyFormatter.Format(modifiers, key)) : null;

    /// <summary>Tried right away, so that nobody saves a shortcut that another app has.</summary>
    private bool IsFree(uint modifiers, uint key)
    {
        if (key == 0 || _entry is not null && (_entry.KeyModifiers, _entry.Key) == (modifiers, key))
            return true;
        const string name = "tried";
        bool isFree = _running.Shortcuts.Set(name, modifiers, key, () => { });
        _running.Shortcuts.Remove(name);
        if (!isFree)
        {
            Tell(Parts.T("Another app has {0}. Choose another one.", HotkeyFormatter.Format(modifiers, key)));
            _isTold = true;
        }

        return isFree;
    }

    /// <summary>What can stand in a snippet, by what it is and not by how it is written.</summary>
    private void OpenBlanks()
    {
        var menu = _menu = Parts.Menu();
        foreach (var (name, blank) in ((string, string)[])[("Date", "{date}"), ("Time", "{time}"), ("The date in a week", "{date+7}"), ("What is on the clipboard", "{clipboard}"), ("Ask me for it", "{ask:" + Parts.T("Name") + "}")])
            menu.Items.Add(Parts.Item(name, () =>
            {
                int at = _text.SelectionStart;
                _text.SelectedText = blank;
                _text.Focus();
                // What it asks for is chosen, so that the next letters replace it.
                if (blank.StartsWith("{ask:", StringComparison.Ordinal))
                    _text.Select(at + 5, blank.Length - 6);
                else
                    _text.CaretIndex = at + blank.Length;
            }, blank));
        menu.PlacementTarget = _insert;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Top;
        Parts.Read(menu);
        menu.IsOpen = true;
    }

    private void Count()
    {
        int letters = _text.Text.Length;
        _count.Text = Parts.Count(letters, "1 character", "{0} characters");
        _save.IsEnabled = _paste.IsEnabled = _change.IsEnabled = letters > 0;
    }

    private void OpenChanges()
    {
        var menu = _menu = Parts.Menu();
        string text = _text.SelectionLength > 0 ? _text.SelectedText : _text.Text;
        foreach (var change in Transforms.All.Where(change => change.Changes(text)))
            menu.Items.Add(Parts.Item(change.Name, () => Apply(change)));
        if (menu.Items.Count == 0)
        {
            const string sentence = "Nothing to change here";
            var nothing = Parts.Item(sentence);
            nothing.IsEnabled = false;
            menu.Items.Add(nothing);
        }

        menu.PlacementTarget = _change;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Top;
        Parts.Read(menu);
        menu.IsOpen = true;
    }

    /// <summary>Of the selected part, or of everything. Ctrl+Z takes it back.</summary>
    private void Apply(Transform change)
    {
        if (_text.SelectionLength == 0)
            _text.SelectAll();
        if (change.Apply(_text.SelectedText) is { } text)
            _text.SelectedText = text;
        _text.Focus();
    }

    /// <summary>Someone who came from the list goes back to it.</summary>
    private void SaveAndClose()
    {
        if (!Save())
            return;
        Close();
        if (_target is not null)
            _running.ShowPickerAt(_target, _savedAs, _former);
    }

    private long _savedAs;

    /// <summary>What was there before, for Ctrl+Z in the list.</summary>
    private History.Former? _former;

    internal bool Save()
    {
        if (_text.Text.Length == 0)
            return false;
        _savedAs = _entry?.Id ?? 0;
        if (_entry is null)
            _savedAs = _running.History.AddSnippet(_title.Text, _text.Text, _group.Text, _keys).Id;
        else
        {
            bool isNew = _text.Text != _saved.Split('\0')[2];
            if (isNew)
                _former ??= _running.History.Remember(_entry.Id);
            if (isNew && !_running.History.Edit(_entry.Id, _text.Text))
            {
                // It got too old, or was deleted, while this window was open. What was written is kept as a new one.
                if (_isSnippet)
                    _savedAs = _running.History.AddSnippet(_title.Text, _text.Text, _group.Text, _keys).Id;
                else
                    _savedAs = _running.History.Add(ClipContent.FromText(_text.Text), _entry.SourceApp, onlyInMemory: _entry.IsSensitive)?.Id ?? 0;
            }
            else if (_isSnippet)
            {
                _running.History.SetTitle(_entry.Id, _title.Text);
                _running.History.SetGroup(_entry.Id, _group.Text);
                _running.History.SetKeys(_entry.Id, _keys.Modifiers, _keys.Key);
            }
        }

        _saved = State();
        return true;
    }

    private void Paste()
    {
        if (_target is null || _text.Text.Length == 0)
            return;
        // A new snippet that is pasted right away was still meant to be kept.
        if (_isSnippet)
            Save();
        // What was changed for this once is a copy of its own. The one it was made from stays as it is.
        else if (_text.Text != _saved.Split('\0')[2] && !_running.Settings.Current.IsPausedNow)
            _running.History.Add(ClipContent.FromText(_text.Text), _entry?.SourceApp, onlyInMemory: _entry?.IsSensitive == true);
        string text = _text.Text;
        _saved = State();
        Close();
        if (_isSnippet && SnippetText.Blanks(text) is { Count: > 0 } blanks)
            new BlanksWindow(_title.Text.Length > 0 ? _title.Text : Parts.T("Fill in"), blanks, answers => PasteNow(text, answers)).Show();
        else
            PasteNow(text, null);
    }

    private void PasteNow(string text, IReadOnlyDictionary<string, string>? answers)
    {
        if (_target is null)
            return;
        bool secret = _entry?.IsSensitive == true;
        Task.Run(() =>
        {
            var result = _isSnippet ? _running.Pasting.PasteSnippet(text, _target, answers) : _running.Pasting.PasteText(text, _target, secret);
            if (result != PasteResult.Pasted)
                Dispatcher.BeginInvoke(() => MessageWindow.Show(result == PasteResult.Failed ? "That didn't work" : "It is on the clipboard", Parts.T("Press {0} where you want it.", HotkeyFormatter.Shown("Ctrl+V"))));
        });
    }
}
