using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using OddSnap.Helpers;
using OddSnap.Services;
using OddSnap.UI;

namespace OddClipboard.UI;

/// <summary>Asks for one line of text, like the name of a group.</summary>
internal sealed class AskWindow : BareWindow
{
    private readonly Wpf.Ui.Controls.TextBox _text;
    private bool _isDone;

    internal AskWindow(string title, string label, string text, bool mayBeEmpty = false, Func<string, string?>? problem = null)
    {
        Title = Parts.T(title);
        Width = Sizes.DialogWidth;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FontFamily = UiChrome.UiFontFamily;
        OddSnapWindowChrome.Apply(this);
        SetResourceReference(ForegroundProperty, "TextFillColorPrimaryBrush");

        var heading = Parts.Line(Title, Sizes.Subtitle, wraps: true);
        heading.FontWeight = FontWeights.SemiBold;
        heading.Margin = new Thickness(0, 0, 0, 16);
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level1);
        _text = new Wpf.Ui.Controls.TextBox { Text = text, PlaceholderText = Parts.T(label), Height = Sizes.ControlHeight, FontSize = Sizes.Text, MaxLength = 80, Padding = new Thickness(12, 4, 12, 4), VerticalContentAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(_text, Parts.T(label));
        var said = Parts.Line("", Sizes.SmallText, "SystemFillColorCautionBrush", wraps: true);
        said.Margin = new Thickness(0, 8, 0, 0);
        said.Visibility = Visibility.Collapsed;
        AutomationProperties.SetLiveSetting(said, AutomationLiveSetting.Polite);
        void Finish()
        {
            string words = _text.Text.Trim();
            if ((words.Length == 0 ? mayBeEmpty ? null : "Type something first." : problem?.Invoke(words)) is { } sentence)
            {
                said.Text = Parts.T(sentence);
                said.Visibility = Visibility.Visible;
                _text.Focus();
                return;
            }

            _isDone = true;
            Close();
        }

        var save = WindowParts.Answer("Save", Finish, does: true);
        save.IsDefault = true;
        var layout = new StackPanel
        {
            Children =
            {
                new Border { Padding = WindowParts.Edge, Child = new StackPanel { Children = { heading, _text, said } } },
                WindowParts.Footer(null, WindowParts.Answer("Cancel", Close, cancels: true), save)
            }
        };
        Content = layout;
        Parts.Read(this);
        UiScale.ApplyToWindow(this, layout, scaleWindowBounds: true);
        Loaded += (_, _) =>
        {
            _text.Focus();
            _text.SelectAll();
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Close();
            }
        };
    }

    /// <summary>Null when it was cancelled.</summary>
    public static string? Ask(Window owner, string title, string label, string text, bool mayBeEmpty = false, Func<string, string?>? problem = null)
    {
        var window = new AskWindow(title, label, text, mayBeEmpty, problem) { Topmost = owner.Topmost };
        if (owner.IsVisible)
            window.Owner = owner;
        window.ShowDialog();
        return window._isDone ? window._text.Text.Trim() : null;
    }
}
