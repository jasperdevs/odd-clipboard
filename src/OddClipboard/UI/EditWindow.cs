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
    private readonly Running _running;
    private readonly ClipEntry? _entry;
    private readonly bool _isSnippet;
    private readonly PasteTarget? _target;
    private readonly TextBox _text, _title, _group;
    private readonly TextBlock _count = Parts.Line("", Sizes.SmallText, "TextFillColorSecondaryBrush");
    private readonly Button _paste, _save, _change;
    private string _saved;

    /// <param name="entry">The one to change, or null for a new snippet.</param>
    /// <param name="target">Where it can be pasted, or null when it was opened from the settings.</param>
    public EditWindow(Running running, ClipEntry? entry, string text, PasteTarget? target, bool isSnippet = false)
    {
        (_running, _entry, _target, _isSnippet) = (running, entry, target, isSnippet || entry?.IsSnippet == true);
        Title = Parts.T(_isSnippet ? entry is null ? "New snippet" : "Edit snippet" : "Edit copy");
        Width = 560;
        Height = _isSnippet ? 480 : 420;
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
            Text = text, AcceptsReturn = true, AcceptsTab = false, TextWrapping = TextWrapping.Wrap, FontSize = Sizes.Text, Padding = new Thickness(12, 8, 12, 8), VerticalContentAlignment = VerticalAlignment.Top,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, ClearButtonEnabled = false, PlaceholderText = Parts.T("Text")
        }, "Text");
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
            names.Children.Add(_title);
            Grid.SetColumn(_group, 2);
            names.Children.Add(_group);
            Put(names, 0);
        }

        _text.Margin = new Thickness(Sizes.WindowEdge, _isSnippet ? 0 : 8, Sizes.WindowEdge, 0);
        Put(_text, 1);
        var hint = Parts.Line(_isSnippet ? Parts.T("{date}, {time}, and {clipboard} are filled in when it is pasted.") : Parts.T("The formatting goes when you save a change."), Sizes.SmallText, "TextFillColorSecondaryBrush", wraps: true);
        var below = new Grid { Margin = new Thickness(Sizes.WindowEdge, 8, Sizes.WindowEdge, 0) };
        below.ColumnDefinitions.Add(new ColumnDefinition());
        below.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        hint.Visibility = _isSnippet || entry?.IsFormatted == true ? Visibility.Visible : Visibility.Collapsed;
        below.Children.Add(hint);
        _count.Margin = new Thickness(16, 0, 0, 0);
        Grid.SetColumn(_count, 1);
        below.Children.Add(_count);
        Put(below, 2);

        _change = WindowParts.Answer("Change", OpenChanges);
        _change.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
        _save = WindowParts.Answer("Save", () =>
        {
            if (Save())
                Close();
        }, does: _target is null, tip: HotkeyFormatter.Shown("Ctrl+S"));
        _paste = WindowParts.Answer("Paste", Paste, does: true, tip: HotkeyFormatter.Shown("Ctrl+Enter"));
        Put(_target is null ? WindowParts.Footer(_change, WindowParts.Answer("Cancel", Close), _save) : WindowParts.Footer(_change, _save, _paste), 3);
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
            if (e.Key == Key.Escape)
                Close();
            else if (e.Key == Key.S && control)
            {
                if (Save())
                    Close();
            }
            else if (e.Key == Key.Enter && control && _target is not null)
                Paste();
            else
                return;
            e.Handled = true;
        };
        Closing += (_, e) =>
        {
            if (State() != _saved && !ThemedConfirmDialog.Confirm(this, "Close without saving?", "What you changed is lost.", "Close", "Keep editing"))
                e.Cancel = true;
        };
        Closed += (_, _) => _running.RestSoon();
    }

    private string State() => _title.Text + "\0" + _group.Text + "\0" + _text.Text;

    private void Count()
    {
        int letters = _text.Text.Length;
        _count.Text = Parts.Count(letters, "1 character", "{0} characters");
        _save.IsEnabled = _paste.IsEnabled = _change.IsEnabled = letters > 0;
    }

    private void OpenChanges()
    {
        var menu = Parts.Menu();
        string text = _text.SelectionLength > 0 ? _text.SelectedText : _text.Text;
        foreach (var change in Transforms.All)
        {
            var item = Parts.Item(change.Name, () => Apply(change));
            item.IsEnabled = change.Changes(text);
            menu.Items.Add(item);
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

    internal bool Save()
    {
        if (_text.Text.Length == 0)
            return false;
        if (_entry is null)
            _running.History.AddSnippet(_title.Text, _text.Text, _group.Text);
        else
        {
            if (_text.Text != _saved.Split('\0', 3)[2] && !_running.History.Edit(_entry.Id, _text.Text))
            {
                // It got too old, or was deleted, while this window was open. What was written is kept as a new one.
                if (_isSnippet)
                    _running.History.AddSnippet(_title.Text, _text.Text, _group.Text);
                else
                    _running.History.Add(ClipContent.FromText(_text.Text), _entry.SourceApp, onlyInMemory: _entry.IsSensitive);
            }
            else if (_isSnippet)
            {
                _running.History.SetTitle(_entry.Id, _title.Text);
                _running.History.SetGroup(_entry.Id, _group.Text);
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
        string text = _text.Text;
        _saved = State();
        Close();
        bool secret = _entry?.IsSensitive == true;
        Task.Run(() =>
        {
            var result = _isSnippet ? _running.Pasting.PasteSnippet(text, _target) : _running.Pasting.PasteText(text, _target, secret);
            if (result != PasteResult.Pasted)
                Dispatcher.BeginInvoke(() => MessageWindow.Show(result == PasteResult.Failed ? "That didn't work" : "It is on the clipboard", Parts.T("Press {0} where you want it.", HotkeyFormatter.Shown("Ctrl+V"))));
        });
    }
}
