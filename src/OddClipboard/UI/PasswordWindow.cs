using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using OddSnap.Helpers;
using OddSnap.Services;
using OddSnap.UI;

namespace OddClipboard.UI;

/// <summary>Asks for the password of a file or folder with copies. A new one is written twice, because nobody can bring it back.</summary>
internal sealed class PasswordWindow : BareWindow
{
    private readonly PasswordBox _first = Box("Password"), _again = Box("The same again");
    private bool _isDone;

    private static PasswordBox Box(string name)
    {
        var box = new PasswordBox { Height = Sizes.ControlHeight, FontSize = Sizes.Text, Padding = new Thickness(12, 4, 12, 4), VerticalContentAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(box, Parts.T(name));
        return box;
    }

    /// <param name="does">What the main button says.</param>
    internal PasswordWindow(string title, string about, string does, bool twice)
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
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level1);
        var line = Parts.Line(Parts.T(about), wraps: true);
        line.Margin = new Thickness(0, 8, 0, 0);
        var said = Parts.Line("", Sizes.SmallText, "SystemFillColorCautionBrush", wraps: true);
        said.Margin = new Thickness(0, 8, 0, 0);
        said.Visibility = Visibility.Collapsed;
        AutomationProperties.SetLiveSetting(said, AutomationLiveSetting.Polite);
        var words = new StackPanel { Children = { heading, line } };
        foreach (var (box, name) in twice ? [(_first, "Password, 8 letters or more"), (_again, "The same again")] : new[] { (_first, "Password") })
        {
            var label = Parts.Line(Parts.T(name));
            label.Margin = new Thickness(0, 16, 0, 6);
            words.Children.Add(label);
            words.Children.Add(box);
        }

        words.Children.Add(said);
        var main = WindowParts.Answer(does, () =>
        {
            string? problem = _first.Password.Length < 8 ? "Use a password with 8 letters or more." : twice && _first.Password != _again.Password ? "The two passwords are not the same." : null;
            if (problem is null)
            {
                _isDone = true;
                Close();
                return;
            }

            said.Text = Parts.T(problem);
            said.Visibility = Visibility.Visible;
            var wrong = _first.Password.Length < 8 ? _first : _again;
            wrong.Focus();
            wrong.SelectAll();
        }, does: true);
        main.IsDefault = true;
        var layout = new StackPanel { Children = { new Border { Padding = WindowParts.Edge, Child = words }, WindowParts.Footer(null, WindowParts.Answer("Cancel", Close, cancels: true), main) } };
        Content = layout;
        Parts.Read(this);
        UiScale.ApplyToWindow(this, layout, scaleWindowBounds: true);
        Loaded += (_, _) => _first.Focus();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape)
                return;
            e.Handled = true;
            Close();
        };
    }

    /// <summary>Null when it was cancelled.</summary>
    public static string? Ask(Window owner, string title, string about, string does, bool twice)
    {
        var window = new PasswordWindow(title, about, does, twice) { Owner = owner };
        window.ShowDialog();
        return window._isDone ? window._first.Password : null;
    }
}
