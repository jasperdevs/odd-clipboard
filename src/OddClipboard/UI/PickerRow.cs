using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OddSnap.Services;
using Brushes = System.Windows.Media.Brushes;
using Button = Wpf.Ui.Controls.Button;
using Color = System.Windows.Media.Color;
using Control = System.Windows.Controls.Control;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Image = System.Windows.Controls.Image;
using Orientation = System.Windows.Controls.Orientation;
using TextBlock = System.Windows.Controls.TextBlock;

namespace OddClipboard.UI;

/// <summary>One copy in the list.</summary>
internal sealed class PickerRow : ListBoxItem
{
    private readonly Border _tile;
    private readonly TextBlock _glyph, _number;
    private readonly Border _mark;
    private readonly TextBlock _markNumber = new() { FontSize = Sizes.SmallText, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly Grid _end;
    private readonly TextBlock _details, _title;
    private readonly PickerWindow _window;
    private Button? _more; // made when the pointer comes, because it takes longer than the rest of the row

    public ClipEntry Entry { get; }

    public PickerRow(ClipEntry entry, DateTime now, int number, PickerWindow window, string query = "")
    {
        Entry = entry;
        _window = window;
        Focusable = false;
        bool isPicture = entry is { Kind: ClipKind.Image, IsSensitive: false };

        var row = new Grid { MinHeight = 40 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _glyph = Parts.Glyph(EntryLook.GlyphOf(entry), Sizes.Icon, "TextFillColorSecondaryBrush");
        _tile = new Border { Width = isPicture ? 88 : 36, Height = isPicture ? 56 : 36, CornerRadius = new CornerRadius(4), ClipToBounds = true, VerticalAlignment = VerticalAlignment.Center, Child = _glyph };
        if (entry.Kind == ClipKind.Color && TextRules.TryReadColor(entry.Text.Trim(), out var color))
        {
            _tile.Background = new SolidColorBrush(Color.FromArgb(color.A, color.R, color.G, color.B));
            _tile.Child = null;
        }
        else
            _tile.SetResourceReference(Border.BackgroundProperty, "SubtleFillColorSecondaryBrush");
        _mark = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(-4, -4, 0, 0), Child = _markNumber, Visibility = Visibility.Collapsed };
        _mark.SetResourceReference(Border.BackgroundProperty, "AccentFillColorDefaultBrush");
        _markNumber.SetResourceReference(TextBlock.ForegroundProperty, "TextOnAccentFillColorPrimaryBrush");
        row.Children.Add(new Grid { Children = { _tile, _mark } });

        string name = EntryLook.TitleOf(entry), asked = query.Trim();
        var title = _title = Parts.Line("");
        // Someone who searched wants to see why this one was found.
        if (asked.Length > 0 && !entry.IsSensitive && (TextRules.PlaceOf(name, asked, out bool hasAll) is not { } place || !hasAll || place > 40) && TextRules.Around(entry.Kind == ClipKind.Image ? entry.PictureText ?? "" : entry.Text, asked, 120) is { } around)
            name = around;
        if (entry.Kind == ClipKind.Text && !entry.IsSensitive && entry.Title is null && TextRules.LooksLikeCode(entry.Text))
            (title.FontFamily, title.FontSize) = (PreviewPane.Code, 13);
        Mark(title, name, entry.IsSensitive ? "" : asked);
        title.HorizontalAlignment = HorizontalAlignment.Left;
        if (entry.Kind is ClipKind.Files or ClipKind.Link or ClipKind.Color)
            title.FlowDirection = System.Windows.FlowDirection.LeftToRight;
        _details = Parts.Line("", Sizes.SmallText, "TextFillColorSecondaryBrush");
        _details.Margin = new Thickness(0, 2, 0, 0);
        var words = new StackPanel { Margin = new Thickness(12, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, Children = { title, _details } };
        Grid.SetColumn(words, 1);
        row.Children.Add(words);

        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (entry.IsPinned)
        {
            var pin = Parts.Glyph("\uE718", Sizes.SmallIcon, "AccentTextFillColorPrimaryBrush");
            pin.Margin = new Thickness(0, 0, 8, 0);
            right.Children.Add(pin);
        }

        _number = Parts.Line(number is >= 0 and < 9 ? (number + 1).ToString() : "", Sizes.SmallText, "TextFillColorTertiaryBrush");
        _number.Width = 32;
        _number.TextAlignment = TextAlignment.Center;
        _number.VerticalAlignment = VerticalAlignment.Center;
        _end = new Grid { MinHeight = Sizes.ControlHeight, Children = { _number } };
        right.Children.Add(_end);
        Grid.SetColumn(right, 2);
        row.Children.Add(right);

        Content = row;
        string whole = entry.IsSensitive ? "" : entry.Kind == ClipKind.Image ? entry.PictureText ?? "" : entry.Text;
        if (whole.Length > 40 || whole.Contains('\n') || entry.Kind == ClipKind.Files)
            ToolTip = whole.Length > 800 ? whole[..800] + "…" : whole;
        ShowTime(now);

        MouseEnter += (_, _) => ShowMore(true);
        MouseLeave += (_, _) => ShowMore(false);
        PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (IsInMore(e))
                return;
            e.Handled = true; // the list must not take the keyboard from the search box
            _isPressed = true;
            _pressedAt = e.GetPosition(this);
        };
        PreviewMouseMove += (_, e) =>
        {
            if (!_isPressed)
                return;
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                _isPressed = false;
                return;
            }

            var way = e.GetPosition(this) - _pressedAt;
            if (Math.Abs(way.X) < SystemParameters.MinimumHorizontalDragDistance * 2 && Math.Abs(way.Y) < SystemParameters.MinimumVerticalDragDistance * 2)
                return;
            _isPressed = false;
            e.Handled = true;
            window.DragOut(this);
        };
        MouseLeftButtonUp += (_, e) =>
        {
            if (!_isPressed || IsInMore(e))
                return;
            _isPressed = false;
            e.Handled = true;
            window.RowClicked(this);
        };
        MouseRightButtonUp += (_, e) =>
        {
            e.Handled = true;
            window.RowMenu(this);
        };
    }

    private bool _isPressed;
    private System.Windows.Point _pressedAt;

    /// <summary>Puts a text into a block, with the words that were searched for in bold.</summary>
    internal static void Mark(TextBlock block, string text, string query)
    {
        var places = query.Trim().Length == 0 ? [] : TextRules.Places(text, query);
        block.Inlines.Clear();
        int at = 0;
        foreach (var (start, length) in places)
        {
            if (start > at)
                EmojiPicture.Add(block, text[at..start]);
            EmojiPicture.Add(block, text.Substring(start, length), FontWeights.SemiBold);
            at = start + length;
        }

        if (at < text.Length)
            EmojiPicture.Add(block, text[at..]);
    }

    private bool IsInMore(System.Windows.Input.MouseEventArgs e)
    {
        if (_more is not { Visibility: Visibility.Visible })
            return false;
        var at = e.GetPosition(_more);
        return at.X >= 0 && at.Y >= 0 && at.X <= _more.ActualWidth && at.Y <= _more.ActualHeight;
    }

    private void ShowMore(bool on)
    {
        if (_more is null)
        {
            _more = Parts.IconButton("\uE712", "More", () => _window.RowMenu(this));
            _more.Focusable = false;
            _end.Children.Add(_more);
        }

        _more.Visibility = on ? Visibility.Visible : Visibility.Hidden;
        _number.Visibility = on ? Visibility.Hidden : Visibility.Visible;
    }

    /// <summary>How long ago it was copied, seen from now.</summary>
    public void ShowTime(DateTime now)
    {
        _details.Text = EntryLook.DetailsOf(Entry, now);
        AutomationProperties.SetName(this, EntryLook.SpokenOf(Entry, now));
    }

    /// <summary>Why it was found, when that was not in the start of the text.</summary>
    public void ShowWords(string words, string query)
    {
        _title.Inlines.Clear();
        Mark(_title, words, query);
    }

    /// <summary>The place it has when several are pasted, or -1.</summary>
    public void ShowMark(int place)
    {
        _mark.Visibility = place < 0 ? Visibility.Collapsed : Visibility.Visible;
        _markNumber.Text = (place + 1).ToString();
    }

    public void ShowPicture(ImageSource picture)
    {
        _tile.Child = new Image { Source = picture, Stretch = Stretch.UniformToFill, FlowDirection = System.Windows.FlowDirection.LeftToRight };
    }

    /// <summary>No larger than the tile on a screen with a scaling of 300 %, because a long list has many of them.</summary>
    public static BitmapSource? Decode(byte[] png, int widest = 264)
    {
        try
        {
            using var stream = new MemoryStream(png, writable: false);
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            if (PictureFiles.TryReadSize(png, out int width, out int height) && (widest == 264 ? Math.Max(264.0 / width, 168.0 / height) : Math.Min((double)widest / width, (double)widest / height)) is < 1 and var scale)
                bitmap.DecodePixelWidth = Math.Max(1, (int)Math.Ceiling(width * scale));
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or NotSupportedException or FormatException or OverflowException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }

    /// <summary>The list item of Windows 11, as in OddSnap's recent captures: a subtle fill, and the accent on the left of the selected one.</summary>
    public static Style ItemStyle()
    {
        var style = new Style(typeof(ListBoxItem));
        style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
        style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(12, 6, 4, 6)));
        style.Setters.Add(new Setter(MarginProperty, new Thickness(0, 0, 4, 2)));
        style.Setters.Add(new Setter(FocusVisualStyleProperty, null));
        style.Setters.Add(new Setter(Control.TemplateProperty, XamlReader.Parse("""
            <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ListBoxItem">
                <Grid>
                    <Border x:Name="Row" CornerRadius="4" Background="Transparent" Padding="{TemplateBinding Padding}">
                        <ContentPresenter HorizontalAlignment="Stretch" VerticalAlignment="Center"/>
                    </Border>
                    <Border x:Name="Pill" Width="3" Height="16" CornerRadius="1.5" HorizontalAlignment="Left"
                            VerticalAlignment="Center" Visibility="Collapsed"
                            Background="{DynamicResource AccentFillColorDefaultBrush}"/>
                </Grid>
                <ControlTemplate.Triggers>
                    <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Row" Property="Background" Value="{DynamicResource SubtleFillColorSecondaryBrush}"/></Trigger>
                    <Trigger Property="IsSelected" Value="True">
                        <Setter TargetName="Row" Property="Background" Value="{DynamicResource SubtleFillColorSecondaryBrush}"/>
                        <Setter TargetName="Pill" Property="Visibility" Value="Visible"/>
                    </Trigger>
                </ControlTemplate.Triggers>
            </ControlTemplate>
            """)));
        return style;
    }
}
