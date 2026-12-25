using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using OddSnap.Services;
using Wpf.Ui.Controls;
using Button = Wpf.Ui.Controls.Button;
using FontFamily = System.Windows.Media.FontFamily;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using MenuItem = System.Windows.Controls.MenuItem;
using TextBlock = System.Windows.Controls.TextBlock;

namespace OddClipboard.UI;

/// <summary>Icons, small buttons and menus, for the windows that are built in code. OddSnap's WindowParts has the rest.</summary>
internal static class Parts
{
    private const string GlyphFont = "Segoe Fluent Icons, Segoe MDL2 Assets";

    public static string T(string text) => LocalizationService.Translate(text);
    public static string T(string template, params object?[] values) => LocalizationService.Format(template, values);

    /// <summary>One word for one, another for more.</summary>
    public static string Count(int count, string one, string more) => count == 1 ? T(one) : T(more, count.ToString("N0", LocalizationService.CurrentCulture));

    /// <summary>
    /// Lets a window or menu read the way of its language. Its texts are translated where they are made: OddSnap's
    /// LocalizationService.ApplyTo remembers the first text of everything and puts it back later, and most texts here change
    /// or are what somebody copied.
    /// </summary>
    public static void Read(FrameworkElement root)
    {
        root.FlowDirection = LocalizationService.ReadsFromTheRight ? System.Windows.FlowDirection.RightToLeft : System.Windows.FlowDirection.LeftToRight;
        root.Language = System.Windows.Markup.XmlLanguage.GetLanguage(LocalizationService.CurrentLanguageCode);
    }

    public static TextBlock Glyph(string glyph, double size, string? color = null)
    {
        var block = new TextBlock { Text = glyph, FontFamily = new FontFamily(GlyphFont), FontSize = size, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        if (color is not null)
            block.SetResourceReference(TextBlock.ForegroundProperty, color);
        return block;
    }

    /// <summary>A button that only has an icon. Its name is in the tip, and for screen readers.</summary>
    public static Button IconButton(string glyph, string name, Action clicked, double size = Sizes.Icon)
    {
        string translated = T(name);
        var button = new Button
        {
            Content = Glyph(glyph, size),
            Appearance = ControlAppearance.Transparent,
            BorderThickness = new Thickness(0),
            Width = Sizes.ControlHeight,
            MinWidth = Sizes.ControlHeight,
            Height = Sizes.ControlHeight,
            Padding = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = translated
        };
        AutomationProperties.SetName(button, translated);
        button.Click += (_, _) => clicked();
        return button;
    }

    public static TextBlock Line(string text, double size = Sizes.Text, string color = "TextFillColorPrimaryBrush", bool wraps = false)
    {
        var block = new TextBlock { Text = text, FontSize = size, TextWrapping = wraps ? TextWrapping.Wrap : TextWrapping.NoWrap, TextTrimming = wraps ? TextTrimming.None : TextTrimming.CharacterEllipsis };
        block.SetResourceReference(TextBlock.ForegroundProperty, color);
        return block;
    }

    public static ContextMenu Menu()
    {
        var menu = new ContextMenu();
        menu.SetResourceReference(FrameworkElement.StyleProperty, "HistoryActionsMenuStyle");
        // A menu is a window of its own, so it doesn't get the size of the one below it.
        if (OddSnap.UI.UiScale.Current is var scale && Math.Abs(scale - 1) > 0.001)
            menu.LayoutTransform = new System.Windows.Media.ScaleTransform(scale, scale);
        return menu;
    }

    public static MenuItem Item(string text, Action? clicked = null, string? keys = null, bool isTranslated = false)
    {
        var item = new MenuItem { Header = Literal(isTranslated ? text : T(text)), InputGestureText = keys ?? "" };
        item.SetResourceReference(FrameworkElement.StyleProperty, "HistoryActionsMenuItem");
        if (clicked is not null)
            item.Click += (_, _) => clicked();
        return item;
    }

    /// <summary>Texts name the keys and places of the look that is shown. That is this system, and in the tests also the others.</summary>
    public static bool IsMac => OddSnap.Helpers.HotkeyFormatter.IsMacStyle;

    /// <summary>In a menu, an underscore marks the letter that opens the item. In the name of a group it is an underscore.</summary>
    private static string Literal(string text) => PartsForThisSystem.MenusHaveKeys ? text.Replace("_", "__") : text;
}
