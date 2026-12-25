using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using OddClipboard.Services;
using OddSnap.Helpers;
using OddSnap.Services;
using OddSnap.UI;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using FontFamily = System.Windows.Media.FontFamily;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Image = System.Windows.Controls.Image;
using TextBlock = System.Windows.Controls.TextBlock;

namespace OddClipboard.UI;

/// <summary>The chosen copy, large, beside the list: the whole picture or text, and where it is from.</summary>
internal sealed class PreviewPane : Border
{
    private const int MostLetters = 20_000;
    private readonly Running _running;
    private readonly Action<string> _paste;
    private readonly Grid _body = new();
    private readonly Grid _facts = new() { Margin = new Thickness(16, 12, 16, 12) };
    private int _version;
    private long _shown = -1;
    private string _query = "";
    private bool _showsSecret;

    /// <param name="paste">Pastes one of the ways to write a color.</param>
    public PreviewPane(Running running, Action<string> paste)
    {
        (_running, _paste) = (running, paste);
        BorderThickness = new Thickness(1, 0, 0, 0);
        SetResourceReference(BorderBrushProperty, "DividerStrokeColorDefaultBrush");
        _facts.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _facts.ColumnDefinitions.Add(new ColumnDefinition());
        var line = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Child = _facts };
        line.SetResourceReference(BorderBrushProperty, "DividerStrokeColorDefaultBrush");
        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition());
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.Children.Add(_body);
        Grid.SetRow(line, 1);
        layout.Children.Add(line);
        Child = layout;
        AutomationProperties.SetName(this, Parts.T("Preview"));
    }

    public void Clear()
    {
        _version++;
        _shown = -1;
        _showsSecret = false;
        _body.Children.Clear();
        _facts.Children.Clear();
        ((Border)_facts.Parent).Visibility = Visibility.Collapsed;
    }

    private ClipEntry? _hidden;
    private string? _text;

    /// <summary>Shows the secret that is chosen, as its button does.</summary>
    public void Reveal()
    {
        if (_hidden is not { } entry)
            return;
        _showsSecret = true;
        _shown = -1;
        Show(entry, _query);
        _showsSecret = true;
    }

    /// <summary>The same copy again changes nothing, so a text that was scrolled stays where it is.</summary>
    public void Show(ClipEntry? entry, string query)
    {
        if (entry is null)
        {
            Clear();
            return;
        }

        // An edited one has another text.
        if (entry.Id == _shown && query == _query && ReferenceEquals(entry.Text, _text))
            return;
        if (entry.Id != _shown)
            _showsSecret = false;
        (_shown, _query, _text) = (entry.Id, query, entry.Text);
        int version = ++_version;
        if (entry is { IsSensitive: true } && !_showsSecret)
        {
            _hidden = entry;
            var show = WindowParts.Answer("Show", Reveal);
            show.Focusable = false;
            show.HorizontalAlignment = HorizontalAlignment.Center;
            show.Margin = new Thickness(0, 12, 0, 0);
            var hidden = Parts.Line(EntryLook.Hidden(entry.Text), Sizes.Subtitle);
            hidden.HorizontalAlignment = HorizontalAlignment.Center;
            Put(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { hidden, show } });
            ShowFacts(entry, null, null);
            return;
        }

        _hidden = null;
        // The small one from the list until the large one is read, so that nothing flashes.
        if (entry.Kind == ClipKind.Image && _running.History.LoadThumbnail(entry.Id) is { } first && PickerRow.Decode(first) is { } early)
        {
            Put(Picture(early, entry));
            ShowFacts(entry, null, null);
        }

        // The list knows a short text already.
        bool isThere = entry is { Kind: ClipKind.Text, IsCut: false };
        if (isThere)
        {
            Put(Words(entry.Text, entry.IsSnippet));
            ShowFacts(entry, entry.Text, null);
        }

        // Loading and reading takes a moment for large ones, and the list must go on moving.
        Task.Run(() =>
        {
            var content = _running.History.Load(entry.Id);
            string? page = Commands.CommandLine.PageOf(_running.History, entry.Id);
            string text = entry.Kind == ClipKind.Files ? string.Join('\n', content?.Files ?? []) : content?.Text ?? entry.Text;
            ImageSource? picture = null;
            if (entry.Kind == ClipKind.Image)
                picture = content?.Get(ClipFormats.Png) is { } png ? PickerRow.Decode(png, 960) : _running.History.LoadThumbnail(entry.Id) is { } small ? PickerRow.Decode(small, 960) : null;
            else if (PickerWindow.PictureFile(entry) is { } path && PickerWindow.ReadPicture(path) is { } data)
                picture = PickerRow.Decode(data, 960);
            var files = entry.Kind == ClipKind.Files ? (content?.Files ?? []).Take(100).Select(path => (Path: path, Size: SizeOf(path))).ToArray() : [];
            Dispatcher.BeginInvoke(() =>
            {
                if (version != _version)
                    return;
                if (!isThere || text != entry.Text)
                    Put(entry.Kind switch
                {
                    ClipKind.Image when picture is not null => Picture(picture, entry),
                    ClipKind.Files => Files(files, picture),
                    ClipKind.Color => Colors(text),
                    ClipKind.Link => Link(entry, text),
                    _ => Words(text, entry.IsSnippet)
                });
                ShowFacts(entry, text, page);
            });
        });
    }

    private void Put(UIElement part)
    {
        _body.Children.Clear();
        _body.Children.Add(part);
    }

    // What it is

    /// <summary>Never larger than it is, and the same size for the small one and the large one.</summary>
    private static Border Picture(ImageSource picture, ClipEntry entry) => new()
    {
        Padding = new Thickness(16),
        Child = new Image { Source = picture, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.Both, MaxWidth = entry.Width > 0 ? entry.Width : double.PositiveInfinity, MaxHeight = entry.Height > 0 ? entry.Height : double.PositiveInfinity, FlowDirection = System.Windows.FlowDirection.LeftToRight, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
    };

    private ScrollViewer Words(string text, bool isSnippet)
    {
        // The blanks of a snippet are no code.
        bool isCode = TextRules.LooksLikeCode(isSnippet ? System.Text.RegularExpressions.Regex.Replace(text, @"\{[^{}\n]*\}", "") : text);
        var block = Parts.Line("", isCode ? 13 : Sizes.Text, wraps: true);
        if (isCode)
            block.FontFamily = Code;
        block.LineHeight = isCode ? 18 : 20;
        int found = _query.Trim().Length > 0 && TextRules.PlaceOf(text, _query, out _) is { } place ? place : 0;
        // A part of a long one, with what was searched for in it.
        int from = text.Length <= MostLetters || found < MostLetters - 1000 ? 0 : text.LastIndexOf('\n', found - 500, 400) is >= 0 and var line ? line + 1 : found - 500;
        int to = Math.Min(text.Length, from + MostLetters);
        PickerRow.Mark(block, (from > 0 ? "…\n" : "") + text[from..to] + (to < text.Length ? "…" : ""), _query);
        if (from == 0 && to == text.Length)
            return ScrolledTo(block, text, found);
        var note = Parts.Line(text.Length > EditWindow.MostLetters ? Parts.T("This is a part of it, because it is so long. The menu can save all of it as a file.") : Parts.T("This is a part of it, because it is so long. {0} shows all of it.", OddSnap.Helpers.HotkeyFormatter.Shown("Ctrl+E")), Sizes.SmallText, "TextFillColorSecondaryBrush", wraps: true);
        note.Margin = new Thickness(0, 12, 0, 0);
        return from > 0 ? Scrolled(new StackPanel { Children = { block, note } }) : ScrolledTo(new StackPanel { Children = { block, note } }, text, found, block);
    }

    /// <summary>With the first word that was searched for in view.</summary>
    private static ScrollViewer ScrolledTo(FrameworkElement part, string text, int found, TextBlock? words = null)
    {
        var scroller = Scrolled(part);
        if (found < 300)
            return scroller;
        words ??= (TextBlock)part;
        scroller.Loaded += (_, _) =>
        {
            // As high as the text before it is.
            var before = new TextBlock { Text = text[..found], FontSize = words.FontSize, FontFamily = words.FontFamily, LineHeight = words.LineHeight, TextWrapping = TextWrapping.Wrap };
            before.Measure(new System.Windows.Size(words.ActualWidth, double.PositiveInfinity));
            scroller.ScrollToVerticalOffset(Math.Max(0, before.DesiredSize.Height - scroller.ViewportHeight / 3));
        };
        return scroller;
    }

    internal static FontFamily Code { get; } = new("Cascadia Mono, Consolas, SF Mono, Menlo, DejaVu Sans Mono, Liberation Mono, monospace");

    private static ScrollViewer Scrolled(UIElement part)
    {
        var scroller = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(16, 14, 16, 12), Content = part, Focusable = false };
        scroller.FocusVisualStyle = null;
        return scroller;
    }

    private ScrollViewer Link(ClipEntry entry, string text)
    {
        var words = new StackPanel();
        if (entry.PageTitle is { Length: > 0 } title)
        {
            var name = Parts.Line("", Sizes.Subtitle, wraps: true);
            name.FontWeight = FontWeights.SemiBold;
            name.Margin = new Thickness(0, 0, 0, 8);
            PickerRow.Mark(name, title, _query);
            words.Children.Add(name);
        }

        var address = Parts.Line("", Sizes.Text, entry.PageTitle is null ? "TextFillColorPrimaryBrush" : "TextFillColorSecondaryBrush", wraps: true);
        address.FlowDirection = System.Windows.FlowDirection.LeftToRight;
        PickerRow.Mark(address, text.Trim(), _query);
        words.Children.Add(address);
        return Scrolled(words);
    }

    private StackPanel Colors(string text)
    {
        var parts = new StackPanel { Margin = new Thickness(16) };
        if (!TextRules.TryReadColor(text.Trim(), out var color))
            return parts;
        var swatch = new Border { Height = 160, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Background = new SolidColorBrush(Color.FromArgb(color.A, color.R, color.G, color.B)), Margin = new Thickness(0, 0, 0, 12) };
        swatch.SetResourceReference(BorderBrushProperty, "ControlStrokeColorDefaultBrush");
        parts.Children.Add(swatch);
        foreach (var form in (string[])["hex", "rgb", "hsl"])
            if (Transforms.ColorAs(text.Trim(), form) is { } written)
            {
                var button = WindowParts.Answer(written, () => _paste(written), tip: Parts.T("Paste"));
                button.Content = written;
                button.Focusable = false;
                button.HorizontalAlignment = HorizontalAlignment.Stretch;
                button.Margin = new Thickness(0, 0, 0, 4);
                AutomationProperties.SetName(button, written);
                parts.Children.Add(button);
            }

        return parts;
    }

    private static ScrollViewer Files((string Path, long? Size)[] files, ImageSource? picture)
    {
        var list = new StackPanel();
        if (picture is not null)
            list.Children.Add(new Image { Source = picture, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, MaxHeight = 320, FlowDirection = System.Windows.FlowDirection.LeftToRight, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 12) });
        foreach (var (path, size) in files)
        {
            var name = Parts.Line(Path.GetFileName(path.TrimEnd('/', '\\')) is { Length: > 0 } last ? last : path, wraps: true);
            var where = Parts.Line((size is null ? Parts.T("It is not there anymore") : size < 0 ? "" : FileSizes.Format(size.Value)) is { Length: > 0 } about ? about + "  ·  " + Path.GetDirectoryName(path) : Path.GetDirectoryName(path) ?? "", Sizes.SmallText, size is null ? "SystemFillColorCautionBrush" : "TextFillColorSecondaryBrush", wraps: true);
            name.FlowDirection = where.FlowDirection = System.Windows.FlowDirection.LeftToRight;
            where.Margin = new Thickness(0, 0, 0, 12);
            list.Children.Add(name);
            list.Children.Add(where);
        }

        return Scrolled(list);
    }

    /// <summary>-1 for a folder, and null when it is gone.</summary>
    private static long? SizeOf(string path)
    {
        // Asking a computer in the network that is off takes half a minute.
        if (path.StartsWith(@"\\", StringComparison.Ordinal))
            return -1;
        try
        {
            return File.Exists(path) ? new FileInfo(path).Length : Directory.Exists(path) ? -1 : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    // Where it is from

    private void ShowFacts(ClipEntry entry, string? text, string? page)
    {
        _facts.Children.Clear();
        _facts.RowDefinitions.Clear();
        ((Border)_facts.Parent).Visibility = Visibility.Visible;
        void Fact(string name, string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return;
            int row = _facts.RowDefinitions.Count;
            _facts.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var label = Parts.Line(Parts.T(name), Sizes.SmallText, "TextFillColorSecondaryBrush");
            label.Margin = new Thickness(0, 2, 16, 2);
            var line = Parts.Line(value, Sizes.SmallText);
            line.Margin = new Thickness(0, 2, 0, 2);
            line.ToolTip = value.Length > 30 ? value : null;
            Grid.SetRow(label, row);
            Grid.SetRow(line, row);
            Grid.SetColumn(line, 1);
            _facts.Children.Add(label);
            _facts.Children.Add(line);
        }

        var culture = LocalizationService.CurrentCulture;
        if (entry.IsSnippet)
            Fact("Shortcut", entry.Key == 0 ? null : OddSnap.Helpers.HotkeyFormatter.Format(entry.KeyModifiers, entry.Key));
        else
        {
            Fact("From", entry.SourceApp is { Length: > 0 } app ? EntryLook.AppName(app) : null);
            Fact("Page", page);
            Fact("Copied", entry.Added.ToLocalTime().ToString("g", culture));
        }

        if (entry.TimesPasted > 0)
            Fact("Pasted", Parts.Count(entry.TimesPasted, "1 time", "{0} times"));
        if (entry is { Kind: ClipKind.Image, Width: > 0 })
            Fact("Size", $"{entry.Width} × {entry.Height}  ·  {FileSizes.Format(entry.Size)}");
        else if (entry.Kind == ClipKind.Text && text is { Length: > 0 })
            Fact("Length", Parts.Count(text.Length, "1 character", "{0} characters") + "  ·  " + Parts.Count(text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length, "1 word", "{0} words"));
        Fact("Group", entry.Group);
        if (entry is { Kind: ClipKind.Image, PictureText: { Length: > 0 } words })
            Fact("Words in it", TextRules.OneLine(words, 200));
    }
}
