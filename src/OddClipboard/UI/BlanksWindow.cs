using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using OddSnap.Helpers;
using OddSnap.Services;
using OddSnap.UI;

namespace OddClipboard.UI;

/// <summary>Asks for what a snippet leaves open, like the name in a reply, before it is pasted.</summary>
internal sealed class BlanksWindow : BareWindow
{
    internal BlanksWindow(string title, IReadOnlyList<Blank> blanks, Action<IReadOnlyDictionary<string, string>> paste)
    {
        Title = title;
        Width = Sizes.DialogWidth;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = UiChrome.UiFontFamily;
        OddSnapWindowChrome.Apply(this);
        SetResourceReference(ForegroundProperty, "TextFillColorPrimaryBrush");

        var heading = Parts.Line(title, Sizes.Subtitle, wraps: true);
        heading.FontWeight = FontWeights.SemiBold;
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level1);
        var fields = new StackPanel { Children = { heading } };
        var boxes = new Dictionary<string, Wpf.Ui.Controls.TextBox>(StringComparer.CurrentCultureIgnoreCase);
        foreach (var blank in blanks)
        {
            var label = Parts.Line(blank.Name);
            label.Margin = new Thickness(0, 16, 0, 6);
            var box = new Wpf.Ui.Controls.TextBox { Text = blank.Usual, Height = Sizes.ControlHeight, FontSize = Sizes.Text, MaxLength = 10_000, Padding = new Thickness(12, 4, 12, 4), VerticalContentAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(box, blank.Name);
            boxes[blank.Name] = box;
            fields.Children.Add(label);
            fields.Children.Add(box);
        }

        var warning = Parts.Line("", Sizes.SmallText, "SystemFillColorCautionBrush", wraps: true);
        warning.Margin = new Thickness(0, 12, 0, 0);
        warning.Visibility = Visibility.Collapsed;
        AutomationProperties.SetLiveSetting(warning, AutomationLiveSetting.Polite);
        fields.Children.Add(warning);
        var does = WindowParts.Answer("Paste", () =>
        {
            // An empty one is mostly a slip, and is asked about once.
            if (warning.Visibility != Visibility.Visible && boxes.FirstOrDefault(box => box.Value.Text.Trim().Length == 0) is { Value: { } empty, Key: { } name })
            {
                warning.Text = Parts.T("{0} is empty. Press Paste again to leave it empty.", name);
                warning.Visibility = Visibility.Visible;
                empty.Focus();
                return;
            }

            Close();
            paste(boxes.ToDictionary(box => box.Key, box => box.Value.Text, StringComparer.CurrentCultureIgnoreCase));
        }, does: true);
        does.IsDefault = true;
        var layout = new StackPanel
        {
            Children =
            {
                new Border { Padding = WindowParts.Edge, Child = new ScrollViewer { MaxHeight = 480, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = fields } },
                WindowParts.Footer(null, WindowParts.Answer("Cancel", Close, cancels: true), does)
            }
        };
        Content = layout;
        Parts.Read(this);
        UiScale.ApplyToWindow(this, layout, scaleWindowBounds: true);
        Loaded += (_, _) =>
        {
            Activate();
            var first = boxes.Values.FirstOrDefault(box => box.Text.Length == 0) ?? boxes.Values.First();
            first.Focus();
            first.SelectAll();
        };
        PreviewKeyDown += (_, e) =>
        {
            // Enter goes to the next blank, and pastes in the last one.
            if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None && boxes.Values.ToList().FindIndex(box => box.IsKeyboardFocusWithin) is >= 0 and var at && at < boxes.Count - 1)
            {
                e.Handled = true;
                var next = boxes.Values.ElementAt(at + 1);
                next.Focus();
                next.SelectAll();
                return;
            }

            if (e.Key != Key.Escape)
                return;
            e.Handled = true;
            Close();
        };
        Closed += (_, _) => Services.Running.Current?.RestSoon();
    }
}
